using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Attributes;

/// <summary>Applies a server-catalogued subscription feature requirement to a controller or action.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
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

    /// <summary>Checks the authenticated building/tenant context before allowing the action.</summary>
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var user = context.HttpContext.User;
        var buildingId = user.FindFirst("buildingId")?.Value;
        if (string.IsNullOrWhiteSpace(buildingId))
        {
            // Platform SuperAdmins retain platform-wide oversight; tenant users must have a building scope.
            if (user.IsInRole("superadmin"))
                return;
            context.Result = new ForbidResult();
            return;
        }

        var tenantClaim = user.FindFirst("tenant_id")?.Value;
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
                context.Result = new ForbidResult();
                return;
            }
            return;
        }

        if (!Guid.TryParse(tenantClaim, out tenantId))
        {
            context.Result = new ForbidResult();
            return;
        }

        var decision = await _entitlements.EvaluateAsync(
            tenantId, _featureKey, context.HttpContext.RequestAborted);
        if (!decision.Enabled)
            context.Result = new ForbidResult();
    }
}
