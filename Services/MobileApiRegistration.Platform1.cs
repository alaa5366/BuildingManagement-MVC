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


/// <summary>Mobile API endpoints for the Platform area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Platform mobile endpoints (segment 9).</summary>
    private static void MapPlatformEndpoints9(IEndpointRouteBuilder endpoints)
    {
endpoints.MapGet("/api/v1/mobile/superadmin/demo-requests", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    HttpResponse response, byte? status, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (status.HasValue && !Enum.IsDefined((DemoRequestStatus)status.Value))
        return Results.BadRequest(new { error = "invalid_demo_request_status" });
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    await using var db = await factory.CreateDbContextAsync(ct);
    var query = db.DemoRequests.AsNoTracking();
    if (status.HasValue) query = query.Where(item => item.Status == (DemoRequestStatus)status.Value);
    var safePage = Math.Clamp(page, 1, 10000);
    var safePageSize = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, 50);
    var total = await query.CountAsync(ct);
    var items = await query.OrderBy(item => item.Status).ThenByDescending(item => item.SubmittedAtUtc)
        .Skip((safePage - 1) * safePageSize).Take(safePageSize)
        .Select(item => new MobileDemoRequestDto(item.DemoRequestId, item.Name, item.Organization,
            item.Email, item.Phone, item.BuildingCountRange, item.Message, (byte)item.Status, item.SubmittedAtUtc))
        .ToArrayAsync(ct);
    return Results.Ok(new MobileDemoRequestsResponse(items, total, safePage, safePageSize));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/demo-requests/{id:guid}/status", async (
    Guid id, MobileDemoRequestStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Enum.IsDefined((DemoRequestStatus)request.Status))
        return Results.BadRequest(new { error = "invalid_demo_request_status" });
    await using var db = await factory.CreateDbContextAsync(ct);
    var item = await db.DemoRequests.SingleOrDefaultAsync(value => value.DemoRequestId == id, ct);
    if (item is null) return Results.NotFound();
    item.Status = (DemoRequestStatus)request.Status;
    item.UpdatedAtUtc = DateTime.UtcNow;
    try { await db.SaveChangesAsync(ct); }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "demo_request_changed_retry" }); }
    await audit.LogAsync("saas.demo-request.status-updated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { item.DemoRequestId, Status = item.Status.ToString() });
    return Results.Ok(new { id, status = (byte)item.Status, updated = true });
}).RequireAuthorization("MobileBearer");
    }
}
