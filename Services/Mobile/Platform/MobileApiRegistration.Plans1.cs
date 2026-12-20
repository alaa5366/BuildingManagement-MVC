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


/// <summary>Mobile API endpoints for the Plans area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Plans mobile endpoints (segment 13).</summary>
    private static void MapPlansEndpoints13(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/superadmin/plans", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var counts = await db.Subscriptions.AsNoTracking()
        .GroupBy(item => item.PlanId)
        .Select(group => new { PlanId = group.Key, Count = group.Count() })
        .ToDictionaryAsync(item => item.PlanId, item => item.Count, ct);
    var featureRows = await db.PlanFeatures.AsNoTracking()
        .Where(item => item.IsEnabled)
        .Select(item => new { item.PlanId, item.FeatureKey })
        .ToListAsync(ct);
    var plans = await db.SubscriptionPlans.AsNoTracking()
        .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
        .Select(item => new { item.PlanId, item.Code, item.Name, item.CurrencyCode,
            item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice,
            item.MaxBuildings, item.MaxUsers, item.IsActive })
        .ToListAsync(ct);
    return Results.Ok(plans.Select(item => new MobileSaasPlanDto(
        item.PlanId, item.Code, item.Name, item.CurrencyCode,
        item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice,
        item.MaxBuildings, item.MaxUsers, item.IsActive, counts.GetValueOrDefault(item.PlanId),
        featureRows.Where(feature => feature.PlanId == item.PlanId).Select(feature => feature.FeatureKey)
            .OrderBy(key => key, StringComparer.Ordinal).ToArray())).ToArray());
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/plans/features", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    return Results.Ok(PlanFeatureCatalog.All.Select(item =>
        new MobilePlanFeatureDto(item.Key, item.Name, item.Description, item.SupportsLimit)).ToArray());
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/plans", async (
    MobilePlanCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();

    var code = (request.Code ?? "").Trim().ToUpperInvariant();
    var name = (request.Name ?? "").Trim();
    var currency = (request.CurrencyCode ?? "").Trim().ToUpperInvariant();
    if (code.Length is < 2 or > 32 || !code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))
        return Results.BadRequest(new { error = "invalid_plan_code" });
    if (name.Length is < 2 or > 100) return Results.BadRequest(new { error = "invalid_plan_name" });
    if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
        return Results.BadRequest(new { error = "invalid_currency" });
    if (request.MonthlyPrice < 0 || request.QuarterlyPrice < 0 || request.SemiAnnualPrice < 0 || request.AnnualPrice < 0)
        return Results.BadRequest(new { error = "negative_price" });
    if (request.AnnualPrice > 0 && request.MonthlyPrice > 0 && request.AnnualPrice > request.MonthlyPrice * 12)
        return Results.BadRequest(new { error = "annual_price_too_high" });
    if (request.MaxBuildings is < 0 or > 100000 || request.MaxUsers is < 0 or > 1000000)
        return Results.BadRequest(new { error = "invalid_limits" });
    var features = request.Features ?? Array.Empty<MobilePlanFeatureSelection>();
    if (features.Any(item => PlanFeatureCatalog.All.All(definition => definition.Key != item.Key)))
        return Results.BadRequest(new { error = "unknown_feature" });

    await using var db = await factory.CreateDbContextAsync(ct);
    if (await db.SubscriptionPlans.AnyAsync(item => item.Code == code, ct))
        return Results.Conflict(new { error = "plan_code_exists" });
    var now = DateTime.UtcNow;
    var plan = new SubscriptionPlanEntity
    {
        PlanId = Guid.NewGuid(),
        Code = code,
        Name = name,
        CurrencyCode = currency,
        MonthlyPrice = request.MonthlyPrice,
        QuarterlyPrice = request.QuarterlyPrice,
        SemiAnnualPrice = request.SemiAnnualPrice,
        AnnualPrice = request.AnnualPrice,
        MaxBuildings = request.MaxBuildings,
        MaxUsers = request.MaxUsers,
        SortOrder = request.SortOrder,
        IsActive = true,
        CreatedAtUtc = now
    };
    db.SubscriptionPlans.Add(plan);
    db.PlanFeatures.AddRange(PlanFeatureCatalog.All.Select(definition =>
    {
        var submitted = features.FirstOrDefault(item => item.Key == definition.Key);
        return new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(),
            PlanId = plan.PlanId,
            FeatureKey = definition.Key,
            IsEnabled = submitted?.Enabled == true,
            LimitValue = definition.SupportsLimit ? submitted?.Limit : null
        };
    }));
    await db.SaveChangesAsync(ct);
    await audit.LogAsync("saas.plan.created", userId: user.FindFirstValue(ClaimTypes.NameIdentifier),
        userRole: "superadmin",
        metadata: new { plan.PlanId, plan.Code, plan.CurrencyCode, plan.MonthlyPrice, plan.AnnualPrice },
        severity: "info");
    return Results.Ok(new { planId = plan.PlanId, code = plan.Code });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/plans/{id:guid}/toggle", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var plan = await db.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == id, ct);
    if (plan is null) return Results.NotFound();
    plan.IsActive = !plan.IsActive;
    plan.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync(ct);
    await audit.LogAsync(plan.IsActive ? "saas.plan.activated" : "saas.plan.deactivated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { plan.PlanId, plan.Code, plan.IsActive }, severity: "info");
    return Results.Ok(new { planId = plan.PlanId, isActive = plan.IsActive });
}).RequireAuthorization("MobileBearer");
    }
}
