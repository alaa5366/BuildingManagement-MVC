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


/// <summary>Mobile API endpoints for the Tenants area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Tenants mobile endpoints (segment 16).</summary>
    private static void MapTenantsEndpoints16(IEndpointRouteBuilder endpoints)
    {

endpoints.MapPost("/api/v1/mobile/superadmin/tenants/{tenantId:guid}/extend", async (
    Guid tenantId, MobileTenantExtendRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantSubscriptionAdministrationService administration,
    HttpContext context, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    var result = await administration.ExtendAsync(actorId, new[] { tenantId }, request.Days,
        request.Reason, context.TraceIdentifier, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "tenant_extend_failed" });
    await audit.LogAsync("saas.tenant.extended", userId: user.FindFirstValue(ClaimTypes.NameIdentifier),
        userRole: "superadmin", metadata: new { tenantId, request.Days, request.Reason }, severity: "info");
    return Results.Ok(new { tenantId, extended = result.ExtendedCount });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/tenants/{tenantId:guid}/status", async (
    Guid tenantId, MobileTenantStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantPlatformStatusService statusService,
    HttpContext context, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    if (!Enum.TryParse<TenantStatus>(request.Status, true, out var status) ||
        status is not (TenantStatus.Active or TenantStatus.Suspended))
        return Results.BadRequest(new { error = "invalid_tenant_status" });
    var result = await statusService.SetStatusAsync(actorId, tenantId, status, request.Reason, context.TraceIdentifier, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "tenant_status_failed" });
    await audit.LogAsync(status == TenantStatus.Suspended ? "saas.tenant.suspended" : "saas.tenant.reactivated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { tenantId, status = status.ToString(), request.Reason },
        severity: status == TenantStatus.Suspended ? "warning" : "info");
    return Results.Ok(new { tenantId, status = result.Status?.ToString() });
}).RequireAuthorization("MobileBearer");
    }
}
