using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Mobile.Application;

/// <summary>Authenticates mobile credentials and discovers every currently authorized role context.</summary>
public sealed class MobileAuthenticationService(IdentityAccountAuthenticationService identity)
{
    public async Task<IReadOnlyList<AuthResult>> AuthenticateAsync(MobileLoginRequest request, CancellationToken cancellationToken)
    {
        var role = request.Role?.Trim();

        if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase) ||
            (string.IsNullOrWhiteSpace(role) && request.Identifier.Contains('@')))
        {
            var superAdmin = await identity.AuthenticateSuperAdminAsync(request.Identifier, request.Credential, cancellationToken);
            return superAdmin.Success ? [superAdmin] : [];
        }

        if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
        {
            var residentResult = await identity.AuthenticateResidentAsync(request.Identifier, request.Credential,
                request.BuildingId, request.ApartmentId, cancellationToken);
            return residentResult is { Success: true } ? [residentResult] : [];
        }

        if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(role, "building-admin", StringComparison.OrdinalIgnoreCase))
        {
            var admins = await identity.AuthenticateAdminContextsAsync(request.Identifier, request.Credential, cancellationToken);
            return admins.Where(x => x.Success &&
                (request.BuildingId is null || x.BuildingIds.Contains(request.BuildingId, StringComparer.OrdinalIgnoreCase))).ToArray();
        }

        if (!string.IsNullOrWhiteSpace(role))
            return [];

        // Verify phone + PIN independently against each supported role. Only successful
        // canonical identity results are returned. The selected context is revalidated
        // before a token is issued.
        var residentTask = identity.AuthenticateResidentAsync(
            request.Identifier, request.Credential, request.BuildingId, request.ApartmentId, cancellationToken);
        var adminTask = identity.AuthenticateAdminContextsAsync(
            request.Identifier, request.Credential, cancellationToken);
        await Task.WhenAll(residentTask, adminTask);

        var matches = new List<AuthResult>();
        if ((await residentTask) is { Success: true } resident)
            matches.Add(resident);

        matches.AddRange((await adminTask).Where(x => x.Success &&
            (request.BuildingId is null || x.BuildingIds.Contains(request.BuildingId, StringComparer.OrdinalIgnoreCase))));

        return matches;
    }

    public Task<TenantSignInContext> ResolveTenantAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.ResolveTenantSignInContextAsync(result, cancellationToken);

    public Task<bool> IsContextStillAuthorizedAsync(AuthResult result, CancellationToken cancellationToken) =>
        identity.IsRoleContextStillAuthorizedAsync(result, cancellationToken);
}
