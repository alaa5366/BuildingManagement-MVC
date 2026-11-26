using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Mobile.Application;

/// <summary>Revalidates the token's current role, tenant and permission before mobile data access.</summary>
public sealed class MobileRequestAuthorizer(
    IDbContextFactory<AppDbContext> factory,
    IdentityAccountAuthenticationService identity,
    TenantFeatureEntitlementService entitlements)
{
    private static readonly IAuthorizationPermissionCatalog PermissionCatalog = new DefaultAuthorizationPermissionCatalog();

    public async Task<bool> IsCurrentContextValidAsync(ClaimsPrincipal principal, CancellationToken cancellationToken = default)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            return false;

        var role = principal.FindFirstValue(ClaimTypes.Role) ?? "";
        var buildingId = principal.FindFirstValue("building_id");
        var apartmentId = principal.FindFirstValue("apartment_id");
        var stamp = principal.FindFirstValue("securityStamp");
        if (string.IsNullOrWhiteSpace(stamp)) return false;

        if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            var platformAuth = AuthResult.Ok(accountId.ToString("D"), role,
                principal.FindFirstValue(ClaimTypes.Email) ?? "", principal.Identity.Name ?? "", [],
                permissions: principal.FindAll("perm").Select(x => x.Value).ToList());
            platformAuth.UsesTargetIdentity = true;
            platformAuth.SecurityStamp = stamp;
            return await identity.IsRoleContextStillAuthorizedAsync(platformAuth, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(buildingId) ||
            !Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId))
            return false;

        var auth = AuthResult.Ok(accountId.ToString("D"), role,
            principal.FindFirstValue(ClaimTypes.Email) ?? "", principal.Identity.Name ?? "",
            [buildingId], apartmentId);
        auth.UsesTargetIdentity = true;
        auth.SecurityStamp = stamp;
        auth.TenantId = tenantId;
        if (!await identity.IsRoleContextStillAuthorizedAsync(auth, cancellationToken)) return false;
        var tenant = await identity.ResolveTenantSignInContextAsync(auth, cancellationToken);
        return tenant.Valid && tenant.TenantId == tenantId;
    }

    public async Task<bool> CanAccessSystemAsync(ClaimsPrincipal principal, string permissionKey, CancellationToken cancellationToken = default)
    {
        if (!string.Equals(principal.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
            !await IsCurrentContextValidAsync(principal, cancellationToken))
            return false;

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var evaluator = new AuthorizationEvaluator(db, PermissionCatalog);
        var decision = await evaluator.EvaluateAsync(principal, permissionKey,
            new ResolvedAuthorizationResource(AuthorizationScopeType.System), DateTime.UtcNow, cancellationToken);
        return decision.Allowed;
    }
    public async Task<bool> HasFeatureAsync(ClaimsPrincipal principal, string featureKey, CancellationToken cancellationToken = default)
    {
        if (!await IsCurrentContextValidAsync(principal, cancellationToken) ||
            !Guid.TryParse(principal.FindFirstValue("tenant_id"), out var tenantId))
            return false;
        var decision = await entitlements.EvaluateAsync(tenantId, featureKey, cancellationToken);
        return decision.Enabled;
    }

    public async Task<bool> CanAccessAsync(
        ClaimsPrincipal principal,
        string permissionKey,
        CancellationToken cancellationToken = default)
    {
        if (principal.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            return false;

        var role = principal.FindFirstValue(ClaimTypes.Role) ?? "";
        var buildingId = principal.FindFirstValue("building_id");
        var apartmentId = principal.FindFirstValue("apartment_id");
        var stamp = principal.FindFirstValue("securityStamp");
        var tenantClaim = principal.FindFirstValue("tenant_id");

        if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(stamp) ||
            !Guid.TryParse(tenantClaim, out var tenantId))
            return false;

        var auth = AuthResult.Ok(accountId.ToString("D"), role,
            principal.FindFirstValue(ClaimTypes.Email) ?? "",
            principal.Identity.Name ?? "",
            [buildingId], apartmentId);
        auth.UsesTargetIdentity = true;
        auth.SecurityStamp = stamp;
        auth.TenantId = tenantId;

        if (!await identity.IsRoleContextStillAuthorizedAsync(auth, cancellationToken))
            return false;

        var currentTenant = await identity.ResolveTenantSignInContextAsync(auth, cancellationToken);
        if (!currentTenant.Valid || currentTenant.TenantId != tenantId)
            return false;

        await using var db = await factory.CreateDbContextAsync(cancellationToken);
        var personId = await db.UserAccounts.AsNoTracking()
            .Where(x => x.AccountId == accountId)
            .Select(x => (Guid?)x.PersonId)
            .SingleOrDefaultAsync(cancellationToken);
        if (personId is null)
            return false;

        var resource = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase)
            ? new ResolvedAuthorizationResource(AuthorizationScopeType.Personal, PersonId: personId)
            : new ResolvedAuthorizationResource(AuthorizationScopeType.Building, BuildingId: buildingId);

        var evaluator = new AuthorizationEvaluator(db, PermissionCatalog);
        var decision = await evaluator.EvaluateAsync(
            principal, permissionKey, resource, DateTime.UtcNow, cancellationToken);
        return decision.Allowed;
    }
}
