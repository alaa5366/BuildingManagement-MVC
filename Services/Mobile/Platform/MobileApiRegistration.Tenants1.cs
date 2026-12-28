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

endpoints.MapGet("/api/v1/mobile/superadmin/tenant-provisioning/options", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();

    await using var db = await factory.CreateDbContextAsync(ct);
    var plans = await db.SubscriptionPlans.AsNoTracking()
        .Where(item => item.IsActive)
        .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
        .Select(item => new MobileTenantProvisionPlanOptionDto(
            item.PlanId, item.Code, item.Name, item.CurrencyCode, item.MonthlyPrice, item.AnnualPrice))
        .ToListAsync(ct);

    var owners = await (
        from account in db.UserAccounts.AsNoTracking()
        join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
        where account.AccountStatus == 1 && !person.IsArchived &&
            person.PrimaryPhone != null && person.PrimaryPhone != "" &&
            db.UserCredentials.Any(credential => credential.AccountId == account.AccountId &&
                credential.CredentialType == 0 &&
                (credential.HashAlgorithm == "BCrypt.Net-Next" || credential.HashAlgorithm == "bcrypt-v1") &&
                credential.RevokedAtUtc == null &&
                (credential.ExpiresAtUtc == null || credential.ExpiresAtUtc > DateTime.UtcNow))
        orderby person.DisplayName, person.PrimaryPhone
        select new MobileTenantProvisionOwnerOptionDto(
            account.AccountId, person.DisplayName, person.PrimaryPhone!))
        .Take(500).ToListAsync(ct);

    var buildings = await db.Buildings.AsNoTracking()
        .Where(item => item.TenantId == null)
        .OrderBy(item => item.BuildingNumber)
        .Select(item => new MobileTenantProvisionBuildingOptionDto(item.Id, item.BuildingNumber, item.Name))
        .ToListAsync(ct);

    return Results.Ok(new MobileTenantProvisionOptionsResponse(plans, owners, buildings));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/tenant-provisioning", async (
    MobileTenantProvisionRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] TenantProvisioningService provisioning, HttpContext context, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();

    var result = await provisioning.ProvisionAsync(actorId, new TenantProvisioningRequest
    {
        TenantKey = request.TenantKey ?? "",
        Name = request.Name ?? "",
        OwnerAccountId = request.OwnerAccountId,
        PlanId = request.PlanId,
        StartTrial = request.StartTrial,
        TrialDays = request.TrialDays,
        TrialEndDateUtc = request.TrialEndDateUtc,
        BuildingIds = request.BuildingIds?.ToList() ?? new List<string>(),
        CorrelationId = context.TraceIdentifier
    }, ct);
    if (!result.Success || !result.TenantId.HasValue)
        return Results.Conflict(new { error = result.Error ?? "tenant_provisioning_failed" });

    await audit.LogAsync("saas.tenant.provisioned", userId: user.FindFirstValue(ClaimTypes.NameIdentifier),
        userRole: "superadmin", metadata: new
        {
            tenantId = result.TenantId, request.TenantKey, request.PlanId,
            request.StartTrial, request.TrialDays, request.TrialEndDateUtc,
            buildingCount = request.BuildingIds?.Count ?? 0
        }, severity: "info");
    return Results.Ok(new MobileTenantProvisionResponse(
        result.TenantId.Value, result.SubscriptionId, result.LicenseId));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/tenants/{tenantId:guid}/extend", async (
    Guid tenantId, MobileTenantExtendRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] TenantSubscriptionAdministrationService administration,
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
    MobileRequestAuthorizer access, [FromServices] TenantPlatformStatusService statusService,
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
