using System.Net;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the resident home-summary endpoint in
/// MobileApiRegistration.Resident1: context validation, role guard, apartment lookup,
/// wallet aggregation and the feature-gated section fallbacks.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileResidentHomeCoverageS08Tests
{
    private const string HomePath = "/api/v1/mobile/resident/home-summary";

    private sealed record HomeFixture(
        Guid TenantId, string BuildingId, string ApartmentId,
        MobileApiSeedCoverageS08.ResidentSeed Resident,
        MobileApiSeedCoverageS08.AdminSeed Admin);

    private static async Task<HomeFixture> SeedAsync(MobileApiCoverageS08Factory factory)
    {
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId, monthlyFee: 500m);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        var admin = await factory.SeedAdminAsync(buildingId, tenantId);
        return new HomeFixture(tenantId, buildingId, apartmentId, resident, admin);
    }

    private static HttpClient ResidentClient(MobileApiCoverageS08Factory factory, HomeFixture fixture,
        bool withStamp = true) =>
        factory.CreateClient(factory.CreateToken(fixture.Resident.AccountId, "resident", fixture.BuildingId,
            fixture.ApartmentId, fixture.TenantId, withStamp ? fixture.Resident.SecurityStamp : null));

    [Fact]
    public async Task Home_summary_without_features_falls_back_to_zero_sections()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory);

        var response = await ResidentClient(factory, fixture).GetAsync(HomePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MobileResidentHomeSummaryResponse>();
        Assert.NotNull(body);
        Assert.Equal("Coverage Tower", body.BuildingName);
        Assert.Equal("1", body.ApartmentLabel);
        Assert.Equal(500m, body.ExpectedMonthly);
        Assert.Equal(0, body.ProgressPercent);
        Assert.Equal(0, body.MonthsCount);
        Assert.Equal(0, body.UnreadCount);
        Assert.Equal(0, body.ActivePollsCount);
        Assert.Equal(0, body.OpenMaintenanceCount);
        Assert.Empty(body.RecentActivity);
    }

    [Fact]
    public async Task Home_summary_with_features_reads_every_enabled_section()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory);
        await factory.EnableTenantFeaturesAsync(fixture.TenantId,
            "wallet", "polls", "notifications", "maintenance");

        var response = await ResidentClient(factory, fixture).GetAsync(HomePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<MobileResidentHomeSummaryResponse>();
        Assert.NotNull(body);
        Assert.False(string.IsNullOrWhiteSpace(body.CurrentMonth));
        Assert.True(body.MonthsCount >= 1);
    }

    [Fact]
    public async Task Home_summary_guards_the_context_role_and_apartment()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory);

        var stale = await ResidentClient(factory, fixture, withStamp: false).GetAsync(HomePath);
        var wrongRole = await factory.CreateClient(factory.CreateToken(fixture.Admin.AccountId, "admin",
            fixture.BuildingId, tenantId: fixture.TenantId,
            securityStamp: fixture.Admin.SecurityStamp)).GetAsync(HomePath);
        var ghostApartmentId = Guid.NewGuid().ToString("N");
        await factory.AddResidentScopeAsync(fixture.Resident.PersonId, fixture.Resident.AccountId,
            fixture.BuildingId, ghostApartmentId);
        var ghostApartment = await factory.CreateClient(factory.CreateToken(
            fixture.Resident.AccountId, "resident", fixture.BuildingId,
            ghostApartmentId, fixture.TenantId,
            fixture.Resident.SecurityStamp)).GetAsync(HomePath);

        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, ghostApartment.StatusCode);
    }
}
