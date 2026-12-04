using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Mobile.Application;

/// <summary>Authenticates credentials first, then lets the caller choose among authorized contexts.</summary>
public sealed class MobileAuthenticationService(IdentityAccountAuthenticationService identity)
{
    public async Task<IReadOnlyList<AuthResult>> AuthenticateAsync(MobileLoginRequest request, CancellationToken cancellationToken)
    {
        var role = request.Role?.Trim();
        if (string.IsNullOrWhiteSpace(role))
        {
            // Do not ask users to guess their role. Resolve all supported identity types
            // using the same credentials, then return only contexts actually authorized.
            var results = new List<AuthResult>();
            var resident = await identity.AuthenticateResidentAsync(request.Identifier, request.Credential,
                request.BuildingId, request.ApartmentId, cancellationToken);
            if (resident is { Success: true }) results.Add(resident);

            var admins = await identity.AuthenticateAdminContextsAsync(request.Identifier, request.Credential, cancellationToken);
            results.AddRange(admins.Where(x => x.Success &&
                (request.BuildingId is null || x.BuildingIds.Contains(request.BuildingId, StringComparer.OrdinalIgnoreCase))));

            var superAdmin = await identity.AuthenticateSuperAdminAsync(request.Identifier, request.Credential, cancellationToken);
            if (superAdmin.Success) results.Add(superAdmin);
            return results;
        }

        if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
        {
            var superAdmin = await identity.AuthenticateSuperAdminAsync(request.Identifier, request.Credential, cancellationToken);
            return superAdmin.Success ? [superAdmin] : [];
        }

        if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
        {
            var resident = await identity.AuthenticateResidentAsync(request.Identifier, request.Credential,
                request.BuildingId, request.ApartmentId, cancellationToken);
            return resident is { Success: true } ? [resident] : [];
        }

        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, "building-admin", StringComparison.OrdinalIgnoreCase))
        {
            var admins = await identity.AuthenticateAdminContextsAsync(request.Identifier, request.Credential, cancellationToken);
            return admins.Where(x => x.Success && (request.BuildingId is null || x.BuildingIds.Contains(request.BuildingId, StringComparer.OrdinalIgnoreCase))).ToArray();
        }

        return [];
    }

    public Task<TenantSignInContext> ResolveTenantAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.ResolveTenantSignInContextAsync(result, cancellationToken);

    public Task<bool> IsContextStillAuthorizedAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.IsRoleContextStillAuthorizedAsync(result, cancellationToken);
}
