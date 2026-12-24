using System.Net;
using System.Net.Http.Json;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the resident phone-correction endpoints in
/// MobileApiRegistration.Resident2: resident submission guards, the admin review
/// queue, and review validation/outcomes.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileResidentPhoneCorrectionsCoverageS08Tests
{
    private const string SubmitPath = "/api/v1/mobile/resident/phone-correction";
    private const string QueuePath = "/api/v1/mobile/admin/phone-corrections";

    private sealed record ResidentFixture(
        Guid TenantId, string BuildingId, string ApartmentId,
        MobileApiSeedCoverageS08.ResidentSeed Resident);

    private static async Task<ResidentFixture> SeedResidentAsync(MobileApiCoverageS08Factory factory)
    {
        var tenantId = await factory.SeedTenantAsync();
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var resident = await factory.SeedResidentAsync(buildingId, apartmentId, tenantId);
        return new ResidentFixture(tenantId, buildingId, apartmentId, resident);
    }

    private static string ResidentToken(MobileApiCoverageS08Factory factory, ResidentFixture fixture,
        bool impersonated = false, bool withStamp = true) =>
        factory.CreateToken(fixture.Resident.AccountId, "resident", fixture.BuildingId,
            fixture.ApartmentId, fixture.TenantId,
            securityStamp: withStamp ? fixture.Resident.SecurityStamp : null,
            impersonated: impersonated);

    [Fact]
    public async Task Submit_requires_a_non_impersonated_resident_context()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);

        var nonResident = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "admin"));
        var impersonated = factory.CreateClient(ResidentToken(factory, fixture, impersonated: true));
        var stale = factory.CreateClient(ResidentToken(factory, fixture, withStamp: false));
        var body = new { requestedPhone = "+201000000055" };

        Assert.Equal(HttpStatusCode.Forbidden, (await nonResident.PostAsJsonAsync(SubmitPath, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await impersonated.PostAsJsonAsync(SubmitPath, body)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await stale.PostAsJsonAsync(SubmitPath, body)).StatusCode);
    }

    [Fact]
    public async Task Submit_validates_the_requested_phone()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);
        var client = factory.CreateClient(ResidentToken(factory, fixture));

        var empty = await client.PostAsJsonAsync(SubmitPath, new { requestedPhone = "" });
        var tooLong = await client.PostAsJsonAsync(SubmitPath, new { requestedPhone = new string('1', 33) });

        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, tooLong.StatusCode);
    }

    [Fact]
    public async Task Submit_accepts_one_pending_request_per_resident()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);
        var client = factory.CreateClient(ResidentToken(factory, fixture));
        var body = new { requestedPhone = "+201000000055" };

        var first = await client.PostAsJsonAsync(SubmitPath, body);
        var second = await client.PostAsJsonAsync(SubmitPath, body);

        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [Fact]
    public async Task Queue_returns_pending_requests_for_a_superadmin()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);
        var superAdmin = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        await factory.GrantRolePermissionAsync("superadmin", AdminPermissions.ManageResidents);
        await factory.SeedPhoneCorrectionRequestAsync(fixture.Resident.PersonId, fixture.BuildingId, fixture.ApartmentId);
        var client = factory.CreateClient(factory.CreateToken(superAdmin.AccountId, "superadmin",
            email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: superAdmin.SecurityStamp));

        var response = await client.GetAsync(QueuePath);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var items = await response.Content.ReadFromJsonAsync<List<QueueItem>>();
        Assert.NotNull(items);
        Assert.Contains(items, item => item.PersonName == "Coverage Resident");
    }

    [Fact]
    public async Task Queue_forbids_a_non_superadmin_without_a_valid_context()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var client = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "admin"));

        var response = await client.GetAsync(QueuePath);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Submit_reports_an_unavailable_registered_phone()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            var person = await db.Persons.FindAsync(fixture.Resident.PersonId);
            person!.PrimaryPhone = "";
            await db.SaveChangesAsync();
        }
        var client = factory.CreateClient(ResidentToken(factory, fixture));

        var response = await client.PostAsJsonAsync(SubmitPath,
            new { requestedPhone = "+201000000055" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Queue_guards_the_superadmin_permission_and_supports_an_admin_context()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var tenantId = await factory.SeedTenantAsync();
        await factory.EnableTenantFeaturesAsync(tenantId, "resident_management");
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var apartmentId = await factory.SeedApartmentAsync(buildingId);
        var superAdmin = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        var admin = await factory.SeedAdminAsync(buildingId, tenantId, AdminPermissions.ManageResidents);
        await factory.SeedPhoneCorrectionRequestAsync(admin.PersonId, buildingId, apartmentId);

        var forbidden = await factory.CreateClient(factory.CreateToken(superAdmin.AccountId, "superadmin",
                email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: superAdmin.SecurityStamp))
            .GetAsync(QueuePath);
        var adminClient = factory.CreateClient(factory.CreateToken(admin.AccountId, "admin",
            buildingId, tenantId: tenantId, securityStamp: admin.SecurityStamp));
        var adminQueue = await adminClient.GetAsync(QueuePath);

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.OK, adminQueue.StatusCode);
        var items = await adminQueue.Content.ReadFromJsonAsync<List<QueueItem>>();
        Assert.NotNull(items);
        Assert.Single(items);
    }

    [Fact]
    public async Task Review_validates_the_reason_and_the_request_state()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var superAdmin = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        var client = factory.CreateClient(factory.CreateToken(superAdmin.AccountId, "superadmin",
            email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: superAdmin.SecurityStamp));
        var missing = Guid.NewGuid();

        var forbidden = await client.PostAsJsonAsync($"{QueuePath}/{missing:D}/review",
            new { approve = true, reason = "verified by phone" });

        await factory.GrantRolePermissionAsync("superadmin", AdminPermissions.ManageResidents);
        var noReason = await client.PostAsJsonAsync($"{QueuePath}/{missing:D}/review",
            new { approve = true, reason = "" });
        var unknownRequest = await client.PostAsJsonAsync($"{QueuePath}/{missing:D}/review",
            new { approve = true, reason = "verified by phone" });

        var tenantId = await factory.SeedTenantAsync();
        await factory.EnableTenantFeaturesAsync(tenantId, "resident_management");
        var buildingId = await factory.SeedBuildingAsync(tenantId);
        var admin = await factory.SeedAdminAsync(buildingId, tenantId, AdminPermissions.ManageResidents);
        var adminReview = await factory.CreateClient(factory.CreateToken(admin.AccountId, "admin",
                buildingId, tenantId: tenantId, securityStamp: admin.SecurityStamp))
            .PostAsJsonAsync($"{QueuePath}/{missing:D}/review",
                new { approve = false, reason = "checked with the resident" });

        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, noReason.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, unknownRequest.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, adminReview.StatusCode);
    }

    [Fact]
    public async Task Review_resolves_a_pending_request_once()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var fixture = await SeedResidentAsync(factory);
        var superAdmin = await factory.SeedSuperAdminAsync(grantManageAdmins: false);
        await factory.GrantRolePermissionAsync("superadmin", AdminPermissions.ManageResidents);
        var requestId = await factory.SeedPhoneCorrectionRequestAsync(
            fixture.Resident.PersonId, fixture.BuildingId, fixture.ApartmentId);
        var client = factory.CreateClient(factory.CreateToken(superAdmin.AccountId, "superadmin",
            email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: superAdmin.SecurityStamp));

        var review = await client.PostAsJsonAsync($"{QueuePath}/{requestId:D}/review",
            new { approve = false, reason = "phone evidence did not match" });
        var repeat = await client.PostAsJsonAsync($"{QueuePath}/{requestId:D}/review",
            new { approve = false, reason = "phone evidence did not match" });

        Assert.Equal(HttpStatusCode.OK, review.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, repeat.StatusCode);
    }

    private sealed record QueueItem(Guid RequestId, string PersonName, string BuildingId,
        string ApartmentId, string PreviousPhone, string RequestedPhone, DateTime RequestedAtUtc);
}
