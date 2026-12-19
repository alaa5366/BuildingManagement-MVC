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
    /// <summary>Maps the Platform mobile endpoints (segment 17).</summary>
    private static void MapPlatformEndpoints17(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/superadmin/overview", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var overview = new MobileSuperAdminOverviewResponse(
        await db.Tenants.CountAsync(ct),
        await db.Tenants.CountAsync(x => x.Status == TenantStatus.Active, ct),
        await db.Tenants.CountAsync(x => x.IsDemo, ct),
        await db.Subscriptions.CountAsync(ct),
        await db.Subscriptions.CountAsync(x => x.Status == SubscriptionStatus.Active, ct),
        await db.Subscriptions.CountAsync(x => x.Status == SubscriptionStatus.Trial, ct));
    return Results.Ok(overview);
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/superadmin/subscriptions", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct))
        return Results.Forbid();

    await using var db = await factory.CreateDbContextAsync(ct);
    var rows = await (
        from subscription in db.Subscriptions.AsNoTracking()
        join tenant in db.Tenants.AsNoTracking() on subscription.TenantId equals tenant.TenantId
        join plan in db.SubscriptionPlans.AsNoTracking() on subscription.PlanId equals plan.PlanId
        orderby subscription.CreatedAtUtc descending, subscription.SubscriptionId
        select new
        {
            tenant.TenantId, tenant.Name, tenant.TenantKey, TenantStatus = tenant.Status, tenant.IsDemo,
            PlanName = plan.Name, SubscriptionStatus = subscription.Status, subscription.BillingCycle,
            subscription.PriceAmount, subscription.CurrencyCode, subscription.CurrentPeriodEndUtc
        }).Take(100).ToListAsync(ct);

    var items = rows.Select(row => new MobileSuperAdminSubscriptionDto(
        row.TenantId, row.Name, row.TenantKey, row.TenantStatus.ToString(), row.IsDemo,
        row.PlanName, row.SubscriptionStatus.ToString(), row.BillingCycle.ToString(),
        row.PriceAmount, row.CurrencyCode, row.CurrentPeriodEndUtc)).ToArray();
    return Results.Ok(new MobileSuperAdminSubscriptionsResponse(items));
}).RequireAuthorization("MobileBearer");
    }
}
