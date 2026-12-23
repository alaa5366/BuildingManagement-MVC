using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using Microsoft.AspNetCore.Http;
using System.Security.Claims;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

/// <summary>
/// Pure guard behavior of the shared mobile application layer: nothing is authorized
/// without an authenticated principal, a security stamp and the right role claims.
/// </summary>
public sealed class MobileApplicationGuardTests
{
    private static MobileRequestAuthorizer CreateAuthorizer() => new(null!, null!, null!);

    [Fact]
    public async Task An_unauthenticated_principal_is_never_a_valid_context()
    {
        var authorizer = CreateAuthorizer();

        Assert.False(await authorizer.IsCurrentContextValidAsync(new ClaimsPrincipal(new ClaimsIdentity())));
    }

    [Fact]
    public async Task A_principal_without_a_security_stamp_is_not_a_valid_context()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))], "Test"));

        Assert.False(await CreateAuthorizer().IsCurrentContextValidAsync(principal));
    }

    [Fact]
    public async Task Only_a_superadmin_can_access_system_permissions()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                new Claim(ClaimTypes.Role, "admin"),
                new Claim("securityStamp", "stamp")
            ], "Test"));

        Assert.False(await CreateAuthorizer().CanAccessSystemAsync(principal, "admins.manage"));
    }

    [Fact]
    public async Task Building_access_requires_building_stamp_and_tenant_claims()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                new Claim(ClaimTypes.Role, "admin"),
                new Claim("building_id", "b1"),
                new Claim("securityStamp", "stamp")
            ], "Test"));

        Assert.False(await CreateAuthorizer().CanAccessAsync(principal, "residents.manage"));
    }

    [Fact]
    public async Task An_unknown_requested_role_returns_no_authentication_context()
    {
        var service = new MobileAuthenticationService(null!);

        var contexts = await service.AuthenticateAsync(
            new MobileLoginRequest("01000000001", "123456", "bogus-role"), CancellationToken.None);

        Assert.Empty(contexts);
    }
}
