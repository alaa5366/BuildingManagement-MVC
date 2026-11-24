using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Attributes;

/// <summary>Applies a server-catalogued subscription feature requirement to a controller or action.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = true, Inherited = true)]
public sealed class PlanFeatureAttribute : TypeFilterAttribute
{
    /// <summary>Initializes a feature requirement using a stable server-owned feature key.</summary>
    public PlanFeatureAttribute(string featureKey) : base(typeof(PlanFeatureAuthorizationFilter))
    {
        Arguments = new object[] { featureKey };
    }
}

/// <summary>Rejects requests when the selected tenant's active subscription does not include the required feature.</summary>
public sealed class PlanFeatureAuthorizationFilter : IAsyncAuthorizationFilter
{
    private readonly string _featureKey;
    private readonly Services.TenantFeatureEntitlementService _entitlements;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    /// <summary>Initializes the plan feature authorization filter.</summary>
    public PlanFeatureAuthorizationFilter(
        string featureKey,
        Services.TenantFeatureEntitlementService entitlements,
        IDbContextFactory<AppDbContext> dbFactory)
    {
        _featureKey = featureKey;
        _entitlements = entitlements;
        _dbFactory = dbFactory;
    }

    private static bool HasMismatchedRequestedBuildingId(
        AuthorizationFilterContext context, string trustedBuildingId)
    {
        foreach (var routeValue in context.RouteData.Values)
        {
            if (routeValue.Key.Equals("buildingId", StringComparison.OrdinalIgnoreCase) &&
                routeValue.Value is not null &&
                !string.Equals(Convert.ToString(routeValue.Value), trustedBuildingId, StringComparison.Ordinal))
                return true;
        }

        var query = context.HttpContext.Request.Query;
        if (query.TryGetValue("buildingId", out var buildingValues))
        {
            foreach (var value in buildingValues)
            {
                if (!string.IsNullOrWhiteSpace(value) &&
                    !string.Equals(value, trustedBuildingId, StringComparison.Ordinal))
                    return true;
            }
        }

        if (query.TryGetValue("buildingIds", out var buildingIdValues))
        {
            foreach (var value in buildingIdValues)
            {
                foreach (var candidate in (value ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (!string.Equals(candidate, trustedBuildingId, StringComparison.Ordinal))
                        return true;
                }
            }
        }

        return false;
    }

    /// <summary>Checks the authenticated building/tenant context before allowing the action.</summary>
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        var buildingId = user.FindFirst("buildingId")?.Value;
        var tenantClaim = user.FindFirst("tenant_id")?.Value;

        // Platform SuperAdmins operating outside an explicit tenant context retain platform-wide access.
        // When they deliberately enter a tenant context, the same tenant entitlement check applies.
        if (user.IsInRole("superadmin") && string.IsNullOrWhiteSpace(tenantClaim))
            return;

        if (string.IsNullOrWhiteSpace(buildingId) || HasMismatchedRequestedBuildingId(context, buildingId))
        {
            context.HttpContext.Items["AccessDeniedReason"] = "PermissionDenied";
            context.Result = new ForbidResult();
            return;
        }

        Guid tenantId;
        if (string.IsNullOrWhiteSpace(tenantClaim))
        {
            // Preserve legacy unassigned buildings, but never let a missing tenant claim
            // bypass plan gates after a building has been assigned to a SaaS tenant.
            await using var db = await _dbFactory.CreateDbContextAsync(context.HttpContext.RequestAborted);
            var assignedTenantId = await db.Buildings.AsNoTracking()
                .Where(item => item.Id == buildingId)
                .Select(item => item.TenantId)
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
            if (assignedTenantId.HasValue)
            {
                context.HttpContext.Items["AccessDeniedReason"] = "PermissionDenied";
                context.Result = new ForbidResult();
                return;
            }
            return;
        }

        if (!Guid.TryParse(tenantClaim, out tenantId))
        {
            context.HttpContext.Items["AccessDeniedReason"] = "PermissionDenied";
            context.Result = new ForbidResult();
            return;
        }

        // A signed tenant claim is not sufficient on its own: prove that the selected
        // building is currently assigned to that same tenant before evaluating entitlements.
        await using (var db = await _dbFactory.CreateDbContextAsync(context.HttpContext.RequestAborted))
        {
            var assignedTenantId = await db.Buildings.AsNoTracking()
                .Where(item => item.Id == buildingId)
                .Select(item => item.TenantId)
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
            if (assignedTenantId != tenantId)
            {
                context.HttpContext.Items["AccessDeniedReason"] = "PermissionDenied";
                context.Result = new ForbidResult();
                return;
            }
        }

        var decision = await _entitlements.EvaluateAsync(
            tenantId, _featureKey, context.HttpContext.RequestAborted);
        if (!decision.Enabled)
        {
            context.HttpContext.Items["AccessDeniedReason"] = decision.Reason switch
            {
                "FeatureNotIncluded" => "FeatureNotIncluded",
                "SubscriptionMissing" or "SubscriptionNotActive" => "SubscriptionUnavailable",
                "TenantUnavailable" => "TenantUnavailable",
                _ => "PermissionDenied"
            };
            context.Result = new ForbidResult();
        }
    }
}
