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


/// <summary>Mobile API endpoints for the TenantBilling area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the TenantBilling mobile endpoints (segment 14).</summary>
    private static void MapTenantBillingEndpoints14(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/tenant-billing", async (
    ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    var summary = await billing.GetBillingSummaryAsync(tenantId, accountId, ct);
    if (summary is null) return Results.Forbid();
    return Results.Ok(MapTenantBilling(summary));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/tenant-billing/payments", async (
    HttpRequest request, ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    if (request.ContentLength is > 15 * 1024 * 1024)
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    if (!request.HasFormContentType) return Results.BadRequest(new { error = "multipart_required" });
    var form = await request.ReadFormAsync(ct);
    var proof = form.Files.GetFile("proof");
    if (proof is null || proof.Length <= 0)
        return Results.BadRequest(new { error = "proof_required" });
    if (!Enum.TryParse<SubscriptionBillingCycle>(form["billingCycle"].ToString(), true, out var cycle))
        return Results.BadRequest(new { error = "invalid_billing_cycle" });
    if (!Enum.TryParse<ManualPaymentMethod>(form["method"].ToString(), true, out var method))
        return Results.BadRequest(new { error = "invalid_payment_method" });
    var reference = form["externalReference"].ToString();
    var result = await billing.SubmitPaymentAsync(tenantId, accountId, cycle, method, reference, proof, ct);
    if (!result.Success) return Results.BadRequest(new { error = result.Error ?? "payment_failed" });
    return Results.Ok(new { paymentId = result.PaymentId });
}).RequireAuthorization("MobileBearer").WithMetadata(
    new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(15 * 1024 * 1024),
    new Microsoft.AspNetCore.Mvc.RequestFormLimitsAttribute { MultipartBodyLengthLimit = 15 * 1024 * 1024 });

endpoints.MapPost("/api/v1/mobile/tenant-billing/start", async (
    MobileTenantSubscriptionStartRequest body, ClaimsPrincipal user, TenantBillingService billing,
    CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    if (!Enum.TryParse<SubscriptionBillingCycle>(body.BillingCycle, true, out var cycle))
        return Results.BadRequest(new { error = "invalid_billing_cycle" });
    var result = await billing.StartNewSubscriptionAsync(tenantId, accountId, body.PlanId, cycle, ct);
    if (!result.Success) return Results.BadRequest(new { error = result.Error ?? "start_failed" });
    return Results.Ok(new { started = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/tenant-billing/proofs/{id:guid}", async (
    Guid id, ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    var tenantId = Guid.TryParse(user.FindFirstValue("tenant_id"), out var parsedTenant) ? parsedTenant : (Guid?)null;
    var accountId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedAccount) ? parsedAccount : (Guid?)null;
    var isPlatformSuperAdmin = string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase);
    var proof = await billing.GetProofDownloadAsync(id, tenantId, accountId, isPlatformSuperAdmin, ct);
    if (proof is null) return Results.NotFound();
    var bytes = await File.ReadAllBytesAsync(proof.FilePath, ct);
    return Results.File(bytes, proof.ContentType, proof.DownloadName);
}).RequireAuthorization("MobileBearer");
    }
}
