using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;


/// <summary>Mobile API endpoints for the Payments area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Payments mobile endpoints (segment 10).</summary>
    private static void MapPaymentsEndpoints10(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/superadmin/payments", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    HttpResponse response, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    await using var db = await factory.CreateDbContextAsync(ct);
    var items = await (
        from payment in db.ManualPayments.AsNoTracking()
        join tenant in db.Tenants.AsNoTracking() on payment.TenantId equals tenant.TenantId
        join proof in db.PaymentProofs.AsNoTracking() on payment.PaymentId equals proof.PaymentId into proofRows
        from proof in proofRows.DefaultIfEmpty()
        where payment.Status == ManualPaymentStatus.PendingReview
        orderby payment.SubmittedAtUtc
        select new MobileSaasPaymentDto(payment.PaymentId, tenant.Name, tenant.TenantKey, payment.Amount,
            payment.CurrencyCode, payment.Method.ToString(), payment.RequestedBillingCycle.ToString(),
            payment.ExternalReference ?? "", payment.SubmittedAtUtc, proof != null))
        .Take(200).ToListAsync(ct);
    return Results.Ok(new MobileSaasPaymentsResponse(items));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/payments/{id:guid}/review", async (
    Guid id, MobileSaasPaymentReviewRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantBillingService billing, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    if ((request.ReviewNotes?.Length ?? 0) > 1000)
        return Results.BadRequest(new { error = "review_notes_too_long" });
    var result = await billing.ReviewPaymentAsync(id, actorId, request.Approve, request.ReviewNotes, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "payment_review_failed" });
    await audit.LogAsync(request.Approve ? "saas.payment.approved" : "saas.payment.rejected",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { paymentId = id, approve = request.Approve },
        severity: request.Approve ? "info" : "warning");
    return Results.Ok(new { paymentId = id, approved = request.Approve });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/payments/{id:guid}/proof", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, TenantBillingService billing, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var proofId = await db.PaymentProofs.AsNoTracking()
        .Where(item => item.PaymentId == id)
        .Select(item => (Guid?)item.PaymentProofId).SingleOrDefaultAsync(ct);
    if (!proofId.HasValue) return Results.NotFound();
    var proof = await billing.GetProofDownloadAsync(proofId.Value, null, null, true, ct);
    if (proof is null) return Results.NotFound();
    var bytes = await File.ReadAllBytesAsync(proof.FilePath, ct);
    return Results.File(bytes, proof.ContentType, proof.DownloadName);
}).RequireAuthorization("MobileBearer");
    }
}
