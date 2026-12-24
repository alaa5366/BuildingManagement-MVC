using System.Net;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the mobile auth endpoints in MobileApiRegistration.Auth1 that do not
/// depend on the SQL-only session/challenge stores: login validation and context
/// discovery, identity guards, /me projection, logout and request validation.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileAuthCoverageS08Tests
{
    private const string DeviceId = "coverage-s08-device-0001";

    [Fact]
    public async Task Logout_without_a_refresh_token_is_a_noop()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/logout", new { refreshToken = "" });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_missing_or_malformed_fields_is_rejected()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient();

        var missing = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new { identifier = "", credential = "", deviceId = "" });
        var shortDevice = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new { identifier = "01000000099", credential = "123456", deviceId = "short" });

        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, shortDevice.StatusCode);
    }

    [Fact]
    public async Task Login_with_unknown_credentials_is_unauthorized()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new { identifier = "01099999999", credential = "123456", deviceId = DeviceId });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_several_resident_scopes_requests_a_context_choice()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var firstApartment = await factory.SeedApartmentAsync(buildingId);
        var secondApartment = await factory.SeedApartmentAsync(buildingId, number: 2, label: "A-2");
        var resident = await factory.SeedResidentAsync(buildingId, firstApartment, tenantId);
        await factory.AddResidentScopeAsync(resident.PersonId, resident.AccountId, buildingId, secondApartment);
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new
            {
                identifier = resident.Phone, credential = "123456", role = "resident", deviceId = DeviceId,
                buildingId, accountContextId = resident.AccountId.ToString("D")
            });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MobileLoginResponse>();
        Assert.NotNull(body);
        Assert.True(body.RequiresContextSelection);
        Assert.False(body.RequiresMfa);
        Assert.Equal(2, body.AvailableContexts.Count);
        Assert.Empty(body.AccessToken);
    }

    [Fact]
    public async Task Login_with_a_building_outside_a_tenant_is_forbidden()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var buildingId = await factory.SeedBuildingAsync();
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId);
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new { identifier = resident.Phone, credential = "123456", role = "resident", deviceId = DeviceId });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Login_with_an_account_without_a_security_stamp_is_forbidden()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        await using (var db = factory.CreateDbContext())
        {
            var account = await db.UserAccounts.FindAsync(resident.AccountId);
            account!.SecurityStamp = "";
            await db.SaveChangesAsync();
        }
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new { identifier = resident.Phone, credential = "123456", role = "resident", deviceId = DeviceId });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Superadmin_login_without_a_security_stamp_is_unauthorized()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var superAdmin = await factory.SeedSuperAdminAsync();
        await using (var db = factory.CreateDbContext())
        {
            var account = await db.UserAccounts.FindAsync(superAdmin.AccountId);
            account!.SecurityStamp = "";
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(),
                AccountId = superAdmin.AccountId,
                CredentialType = 0,
                CredentialHash = new BcryptPasswordHasher().HashPin("123456"),
                HashAlgorithm = "BCrypt.Net-Next",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login",
            new
            {
                identifier = MobileApiCoverageS08Factory.SuperAdminEmail,
                credential = "123456",
                deviceId = DeviceId
            });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Me_projects_the_authenticated_context()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var superAdmin = await factory.SeedSuperAdminAsync();
        await using (var db = factory.CreateDbContext())
        {
            var account = await db.UserAccounts.FindAsync(superAdmin.AccountId);
            account!.MustChangePin = true;
            await db.SaveChangesAsync();
        }
        var tenantId = Guid.NewGuid();
        var client = factory.CreateClient(factory.CreateToken(superAdmin.AccountId, "superadmin",
            email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: superAdmin.SecurityStamp,
            mfaVerifiedAt: DateTimeOffset.UtcNow, tenantId: tenantId,
            permissions: new[] { "wallet.read" }));

        var response = await client.GetAsync("/api/v1/mobile/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MobileMeResponse>();
        Assert.NotNull(body);
        Assert.Equal(superAdmin.AccountId.ToString("D"), body.AccountId);
        Assert.Equal("superadmin", body.Role);
        Assert.Equal(tenantId, body.TenantId);
        Assert.Contains("wallet.read", body.Permissions);
        Assert.True(body.MustChangePin);
    }

    [Fact]
    public async Task Me_without_a_revalidatable_context_is_unauthorized()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "resident"));

        var response = await client.GetAsync("/api/v1/mobile/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Mfa_verify_and_refresh_validate_their_requests()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient();

        var mfa = await client.PostAsJsonAsync("/api/v1/mobile/auth/mfa/verify",
            new { challengeToken = "", code = "", deviceId = "" });
        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh",
            new { refreshToken = "", deviceId = "" });

        Assert.Equal(HttpStatusCode.Unauthorized, mfa.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }
}
