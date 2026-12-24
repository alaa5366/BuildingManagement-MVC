using System.Net;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the account-inventory endpoints in
/// MobileApiRegistration.Accounts1: the SuperAdmin guard, the paginated inventory,
/// and the managed account status/PIN mutations.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileAccountsCoverageS08Tests
{
    private const string AccountsPath = "/api/v1/mobile/superadmin/accounts";

    [Fact]
    public async Task Non_superadmin_impersonated_and_anonymous_actor_tokens_are_forbidden()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var accountId = Guid.NewGuid();

        var nonSuperAdmin = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "admin"));
        var impersonated = factory.CreateClient(factory.CreateSuperAdminToken(seed, impersonated: true));
        var withoutActor = factory.CreateClient(factory.CreateSuperAdminToken(seed, includeAccountId: false));

        var inventory = await nonSuperAdmin.GetAsync($"{AccountsPath}?page=1&pageSize=20");
        var impersonatedInventory = await impersonated.GetAsync($"{AccountsPath}?page=1&pageSize=20");
        var status = await withoutActor.PatchAsJsonAsync($"{AccountsPath}/{accountId:D}/status",
            new { activate = false, identityVerified = false });

        Assert.Equal(HttpStatusCode.Forbidden, inventory.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, impersonatedInventory.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, status.StatusCode);
    }

    [Fact]
    public async Task Inventory_returns_the_seeded_accounts_with_paging_metadata()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var response = await client.GetAsync($"{AccountsPath}?page=1&pageSize=20&search=Coverage&role=resident&status=active");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MobileSuperAdminAccountsResponse>();
        Assert.NotNull(body);
        Assert.Equal(20, body.PageSize);
        Assert.Contains(body.Items, item => item.Name == "Coverage Resident");
        Assert.True(body.TotalAccounts >= 2);
    }

    [Fact]
    public async Task Status_mutation_reports_unknown_and_unverifiable_accounts()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var unknown = await client.PatchAsJsonAsync($"{AccountsPath}/{Guid.NewGuid():D}/status",
            new { activate = true, identityVerified = true });
        var unverified = await client.PatchAsJsonAsync($"{AccountsPath}/{resident.AccountId:D}/status",
            new { activate = true, identityVerified = false });

        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.False((await unknown.Content.ReadFromJsonAsync<MobileAccountMutationResponse>())!.Success);
        Assert.Equal(HttpStatusCode.OK, unverified.StatusCode);
        var unverifiedBody = await unverified.Content.ReadFromJsonAsync<MobileAccountMutationResponse>();
        Assert.NotNull(unverifiedBody);
        Assert.False(unverifiedBody.Success);
        Assert.False(string.IsNullOrWhiteSpace(unverifiedBody.Message));
    }

    [Fact]
    public async Task Status_mutation_deactivates_and_reactivates_a_verified_resident()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var deactivate = await client.PatchAsJsonAsync($"{AccountsPath}/{resident.AccountId:D}/status",
            new { activate = false, identityVerified = false });
        var activate = await client.PatchAsJsonAsync($"{AccountsPath}/{resident.AccountId:D}/status",
            new { activate = true, identityVerified = true });

        Assert.True((await deactivate.Content.ReadFromJsonAsync<MobileAccountMutationResponse>())!.Success);
        Assert.True((await activate.Content.ReadFromJsonAsync<MobileAccountMutationResponse>())!.Success);
    }

    [Fact]
    public async Task Pin_reset_requires_identity_verification_then_issues_a_temporary_pin()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var unverified = await client.PostAsJsonAsync($"{AccountsPath}/{resident.AccountId:D}/reset-pin",
            new { identityVerified = false });
        var verified = await client.PostAsJsonAsync($"{AccountsPath}/{resident.AccountId:D}/reset-pin",
            new { identityVerified = true });

        Assert.False((await unverified.Content.ReadFromJsonAsync<MobileAccountMutationResponse>())!.Success);
        var verifiedBody = await verified.Content.ReadFromJsonAsync<MobileAccountMutationResponse>();
        Assert.NotNull(verifiedBody);
        Assert.True(verifiedBody.Success);
        Assert.Matches("^[0-9]{6}$", verifiedBody.TemporaryPin);
        var cacheControl = verified.Headers.CacheControl?.ToString() ?? "";
        Assert.Contains("no-store", cacheControl);
        Assert.Contains("no-cache", cacheControl);
    }
}
