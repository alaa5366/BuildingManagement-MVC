using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Mobile.Application;

/// <summary>Adapts the canonical BuildingManagement identity service to mobile contracts.</summary>
public sealed class MobileAuthenticationService(IdentityAccountAuthenticationService identity)
{
    public async Task<IReadOnlyList<AuthResult>> AuthenticateAsync(MobileLoginRequest request, CancellationToken cancellationToken)
    {
        if (string.Equals(request.Role, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            var superAdmin = await identity.AuthenticateSuperAdminAsync(request.Identifier, request.Credential, cancellationToken);
            return superAdmin.Success ? [superAdmin] : [];
        }

        if (string.Equals(request.Role, "resident", StringComparison.OrdinalIgnoreCase))
        {
            var resident = await identity.AuthenticateResidentAsync(request.Identifier, request.Credential,
                request.BuildingId, request.ApartmentId, cancellationToken);
            return resident is { Success: true } ? [resident] : [];
        }

        if (string.Equals(request.Role, "admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(request.Role, "building-admin", StringComparison.OrdinalIgnoreCase))
        {
            var admins = await identity.AuthenticateAdminContextsAsync(request.Identifier, request.Credential, cancellationToken);
            return admins.Where(x => x.Success && (request.BuildingId is null || x.BuildingIds.Contains(request.BuildingId, StringComparer.OrdinalIgnoreCase))).ToArray();
        }

        // SuperAdmin is intentionally not enabled in this first slice: the mobile flow must complete
        // the existing MFA/step-up policy before any platform token is issued.
        return [];
    }

    public Task<TenantSignInContext> ResolveTenantAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.ResolveTenantSignInContextAsync(result, cancellationToken);

    public Task<bool> IsContextStillAuthorizedAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.IsRoleContextStillAuthorizedAsync(result, cancellationToken);
}
