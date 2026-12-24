using System.Net;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the QR endpoints in MobileApiRegistration.Resident1: admin/resident
/// context guards, permission and feature checks, apartment listing, badge rendering
/// and access-link issuance.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileResidentQrCoverageS08Tests
{
    private sealed record QrFixture(
        Guid TenantId, string BuildingId, string ApartmentId,
        MobileApiSeedCoverageS08.AdminSeed Admin,
        MobileApiSeedCoverageS08.ResidentSeed Resident);

    private static async Task<QrFixture> SeedAsync(MobileApiCoverageS08Factory factory, params string[] features)
    {
        var tenantId = await factory.SeedTenantAsync();
        if (features.Length > 0) await factory.EnableTenantFeaturesAsync(tenantId, features);
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var admin = await factory.SeedAdminAsync(buildingId, tenantId, AdminPermissions.ManageResidents);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        return new QrFixture(tenantId, buildingId, apartmentId, admin, resident);
    }

    private static HttpClient AdminClient(MobileApiCoverageS08Factory factory, QrFixture fixture,
        bool withStamp = true) =>
        factory.CreateClient(factory.CreateToken(fixture.Admin.AccountId, "admin", fixture.BuildingId,
            tenantId: fixture.TenantId,
            securityStamp: withStamp ? fixture.Admin.SecurityStamp : null));

    private static HttpClient ResidentClient(MobileApiCoverageS08Factory factory, QrFixture fixture) =>
        factory.CreateClient(factory.CreateToken(fixture.Resident.AccountId, "resident", fixture.BuildingId,
            fixture.ApartmentId, fixture.TenantId, fixture.Resident.SecurityStamp));

    [Fact]
    public async Task Qr_apartments_requires_context_permission_and_feature()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory);
        var noStamp = factory.CreateClient(factory.CreateToken(fixture.Admin.AccountId, "admin"));
        var adminWithoutPermission = await factory.SeedAdminAsync(fixture.BuildingId, fixture.TenantId);
        var noPermission = factory.CreateClient(factory.CreateToken(adminWithoutPermission.AccountId, "admin",
            fixture.BuildingId, tenantId: fixture.TenantId, securityStamp: adminWithoutPermission.SecurityStamp));

        var unauthorized = await noStamp.GetAsync("/api/v1/mobile/qr/apartments");
        var forbiddenPermission = await noPermission.GetAsync("/api/v1/mobile/qr/apartments");
        var forbiddenFeature = await AdminClient(factory, fixture).GetAsync("/api/v1/mobile/qr/apartments");
        await factory.EnableTenantFeaturesAsync(fixture.TenantId, "qr_access");
        var allowed = await AdminClient(factory, fixture).GetAsync("/api/v1/mobile/qr/apartments");

        Assert.Equal(HttpStatusCode.Unauthorized, unauthorized.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenPermission.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbiddenFeature.StatusCode);
        Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        var options = await allowed.Content.ReadFromJsonAsync<List<MobileQrApartmentOption>>();
        Assert.NotNull(options);
        Assert.Single(options);
        Assert.Equal(fixture.ApartmentId, options[0].ApartmentId);
    }

    [Fact]
    public async Task Apartment_badge_serves_a_png_for_admins_and_residents()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory, "qr_access");
        var admin = AdminClient(factory, fixture);
        var resident = ResidentClient(factory, fixture);

        var missingApartment = await admin.GetAsync("/api/v1/mobile/qr/apartment-badge");
        var unknownApartment = await admin.GetAsync($"/api/v1/mobile/qr/apartment-badge?apartmentId={Guid.NewGuid():N}");
        var adminBadge = await admin.GetAsync($"/api/v1/mobile/qr/apartment-badge?apartmentId={fixture.ApartmentId}");
        var residentBadge = await resident.GetAsync("/api/v1/mobile/qr/apartment-badge");
        var superAdmin = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        var superAdminBadge = await factory.CreateClient(factory.CreateToken(superAdmin.AccountId,
                "superadmin", email: MobileApiCoverageS08Factory.SuperAdminEmail,
                tenantId: fixture.TenantId, securityStamp: superAdmin.SecurityStamp))
            .GetAsync($"/api/v1/mobile/qr/apartment-badge?apartmentId={fixture.ApartmentId}");

        Assert.Equal(HttpStatusCode.BadRequest, missingApartment.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownApartment.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminBadge.StatusCode);
        Assert.Equal("image/png", adminBadge.Content.Headers.ContentType?.MediaType);
        Assert.Contains("no-store", adminBadge.Headers.CacheControl?.ToString() ?? "");
        Assert.Equal(HttpStatusCode.OK, residentBadge.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, superAdminBadge.StatusCode);
    }

    [Fact]
    public async Task Access_link_validates_the_request_and_issues_a_token()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedAsync(factory, "qr_access");
        var admin = AdminClient(factory, fixture);
        var resident = ResidentClient(factory, fixture);

        var missingApartment = await admin.PostAsJsonAsync("/api/v1/mobile/qr/access-link",
            new { apartmentId = "", minutes = 10, oneTime = true });
        var invalidMinutes = await admin.PostAsJsonAsync("/api/v1/mobile/qr/access-link",
            new { apartmentId = fixture.ApartmentId, minutes = 0, oneTime = true });
        var unknownApartment = await admin.PostAsJsonAsync("/api/v1/mobile/qr/access-link",
            new { apartmentId = Guid.NewGuid().ToString("N"), minutes = 10, oneTime = true });
        var created = await admin.PostAsJsonAsync("/api/v1/mobile/qr/access-link",
            new { apartmentId = fixture.ApartmentId, minutes = 10, oneTime = true });
        var forbidden = await resident.PostAsJsonAsync("/api/v1/mobile/qr/access-link",
            new { apartmentId = fixture.ApartmentId, minutes = 10, oneTime = true });

        Assert.Equal(HttpStatusCode.BadRequest, missingApartment.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, invalidMinutes.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownApartment.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var link = await created.Content.ReadFromJsonAsync<MobileQrAccessLinkResponse>();
        Assert.NotNull(link);
        Assert.Equal(fixture.ApartmentId, link.ApartmentId);
        Assert.Contains("/QrAccess/Enter?token=", link.Url);
        Assert.True(link.OneTime);
    }
}
