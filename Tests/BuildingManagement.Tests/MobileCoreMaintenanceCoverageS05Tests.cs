using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the maintenance listing and creation endpoints of
/// MobileApiRegistration.Services1.cs: resident/admin guards, feature and permission checks,
/// payload validation, and the resident request creation path.
/// </summary>
public sealed class MobileCoreMaintenanceCoverageS05Tests
{
    [Fact]
    public async Task ListingMaintenance_WithoutBuildingClaim_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(buildingId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingMaintenance_ForAnUnknownRole_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var user = MobileCoreHarnessCoverageS05.Principal("guest", Guid.NewGuid(), "guest@s05.test",
            MobileCoreHarnessCoverageS05.BuildingId, null, MobileCoreHarnessCoverageS05.SecurityStamp);

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance", user,
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingMaintenance_ResidentWithoutFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "maintenance")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingMaintenance_ResidentMissingApartment_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(apartmentId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingMaintenance_ResidentGetsApartmentAndBuildingWideRequests()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "Own apartment");
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "Building wide", apartmentId: null);
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "Other apartment",
                apartmentId: MobileCoreHarnessCoverageS05.SecondApartmentId);
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "Cancelled", status: 3);
        });

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(2, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(2, json.RootElement.GetProperty("totalItems").GetInt32());
        Assert.Equal(1, json.RootElement.GetProperty("currentPage").GetInt32());
    }

    [Fact]
    public async Task ListingMaintenance_AdminWithoutManagePermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "maintenance.manage")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingMaintenance_AdminGetsPagedRequests()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "First");
            MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db, "Second");
        });

        var response = await harness.SendAsync("GET", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "1")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(1, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(2, json.RootElement.GetProperty("totalItems").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("totalPages").GetInt32());
    }

    [Fact]
    public async Task CreatingMaintenance_AsAdmin_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title = "Broken door" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreatingMaintenance_WithoutBuildingOrApartment_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var noBuilding = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(buildingId: null), body: new { title = "Broken door" });
        var noApartment = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(apartmentId: null), body: new { title = "Broken door" });

        Assert.Equal((int)HttpStatusCode.Forbidden, noBuilding.StatusCode);
        Assert.Equal((int)HttpStatusCode.Forbidden, noApartment.StatusCode);
    }

    [Fact]
    public async Task CreatingMaintenance_WithoutFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "maintenance")));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = "Broken door" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreatingMaintenance_WithInvalidPayload_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var emptyTitle = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = "" });
        var blankTitle = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = "   " });
        var longTitle = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = new string('x', 201) });
        var longDescription = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(),
            body: new { title = "Title", description = new string('d', 4001) });
        var longCategory = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(),
            body: new { title = "Title", category = new string('c', 101) });

        Assert.All(new[] { emptyTitle, blankTitle, longTitle, longDescription, longCategory },
            response => Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task CreatingMaintenance_CreatesResidentRequest()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(),
            body: new { title = "  Broken door  ", description = "Details", category = "Door" });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal("Broken door", json.RootElement.GetProperty("title").GetString());
        Assert.Equal("open", json.RootElement.GetProperty("status").GetString());
        await using var db = harness.CreateDbContext();
        var saved = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal("Broken door", saved.Title);
        Assert.Equal(MobileCoreHarnessCoverageS05.ApartmentId, saved.ApartmentId);
        Assert.Equal("Door", saved.Category);
    }

    [Fact]
    public async Task CreatingMaintenance_ForAnInactiveApartment_ReturnsNotFound()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.Apartments.Single(
            item => item.Id == MobileCoreHarnessCoverageS05.ApartmentId).IsClosed = true);

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = "Broken door" });

        Assert.Equal((int)HttpStatusCode.NotFound, response.StatusCode);
    }
}
