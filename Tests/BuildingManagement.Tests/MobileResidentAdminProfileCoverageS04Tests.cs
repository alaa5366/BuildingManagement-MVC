using System.Text.Json;
using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S04 coverage for the resident profile endpoints: listing occupants, creating a resident
/// (validation, conflict and success), and updating a resident (validation, scope checks and
/// the persisted profile change).
/// </summary>
public sealed class MobileResidentAdminProfileCoverageS04Tests
{
    private const string ResidentsRoute = "/api/v1/mobile/admin/residents";
    private const string ResidentRoute = "/api/v1/mobile/admin/residents/{id}";

    [Fact]
    public async Task Residents_read_lists_the_building_occupants()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, name: "Resident Listed");

        var response = await harness.InvokeAsync("GET", ResidentsRoute);

        Assert.Equal(200, response.Status);
        using var document = JsonDocument.Parse(response.Body);
        var residents = document.RootElement.GetProperty("residents");
        Assert.Equal(1, residents.GetArrayLength());
        Assert.Equal(occupancyId.ToString("D"), residents[0].GetProperty("id").GetString());
        Assert.Equal("Resident Listed", residents[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Resident_create_persists_a_new_resident()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var response = await harness.InvokeAsync("POST", ResidentsRoute, new
        {
            apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId,
            name = "New Resident", phone = "01000000020", whatsapp = "01000000021",
            email = "new@example.test", isPrimary = true, isOwner = true
        });

        Assert.Equal(200, response.Status);
        using var document = JsonDocument.Parse(response.Body);
        Assert.Equal("New Resident", document.RootElement.GetProperty("name").GetString());
        await using var db = harness.DbFactory.CreateDbContext();
        Assert.True(await db.ApartmentOccupancies.AnyAsync(item =>
            item.BuildingId == MobileBuildingManagementHarnessCoverageS04.BuildingId &&
            item.ApartmentId == MobileBuildingManagementHarnessCoverageS04.ApartmentId));
        Assert.True(await db.Persons.AnyAsync(item => item.DisplayName == "New Resident"));
    }

    [Fact]
    public async Task Resident_create_rejects_invalid_payloads()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var invalidBodies = new object[]
        {
            new { apartmentId = "", name = "Resident", phone = "01000000020" },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = "", phone = "01000000020" },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = "R", phone = "01000000020" },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = new string('r', 161), phone = "01000000020" },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = "Resident", phone = new string('1', 41) },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = "Resident", phone = "01000000020", whatsapp = new string('1', 41) },
            new { apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId, name = "Resident", phone = "01000000020", email = new string('e', 255) }
        };

        foreach (var body in invalidBodies)
        {
            var response = await harness.InvokeAsync("POST", ResidentsRoute, body);
            Assert.Equal(400, response.Status);
        }
    }

    [Fact]
    public async Task Resident_create_returns_conflict_when_the_apartment_is_unknown()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var response = await harness.InvokeAsync("POST", ResidentsRoute, new
        {
            apartmentId = "missing-apartment", name = "Resident", phone = "01000000020"
        });

        Assert.Equal(409, response.Status);
        Assert.Contains("apartment-not-found", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resident_update_persists_the_profile_change()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, name: "Before Update");

        var response = await harness.InvokeAsync("PUT", ResidentRoute, new
        {
            name = "After Update", phone = "01000000030", whatsapp = "01000000031",
            email = "after@example.test", isPrimary = false, isOwner = true
        }, routeValues: Route(occupancyId));

        Assert.Equal(200, response.Status);
        using var document = JsonDocument.Parse(response.Body);
        Assert.Equal("After Update", document.RootElement.GetProperty("name").GetString());
        await using var db = harness.DbFactory.CreateDbContext();
        Assert.True(await db.Persons.AnyAsync(item => item.DisplayName == "After Update"));
    }

    [Fact]
    public async Task Resident_update_rejects_invalid_payloads()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness);
        var invalidBodies = new object[]
        {
            new { name = "", phone = "01000000030" },
            new { name = "R", phone = "01000000030" },
            new { name = new string('r', 161), phone = "01000000030" },
            new { name = "Resident", phone = new string('1', 41) },
            new { name = "Resident", phone = "01000000030", whatsapp = new string('1', 41) },
            new { name = "Resident", phone = "01000000030", email = new string('e', 255) }
        };

        foreach (var body in invalidBodies)
        {
            var response = await harness.InvokeAsync("PUT", ResidentRoute, body, routeValues: Route(occupancyId));
            Assert.Equal(400, response.Status);
        }
    }

    [Fact]
    public async Task Resident_update_returns_not_found_for_an_unknown_or_foreign_resident()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var foreignOccupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, buildingId: "other-building");
        var body = new { name = "Resident", phone = "01000000030" };

        var unknown = await harness.InvokeAsync("PUT", ResidentRoute, body,
            routeValues: Route(Guid.Parse("55555555-5555-5555-5555-555555555555")));
        var foreign = await harness.InvokeAsync("PUT", ResidentRoute, body, routeValues: Route(foreignOccupancyId));

        Assert.Equal(404, unknown.Status);
        Assert.Equal(404, foreign.Status);
    }

    private static Dictionary<string, string> Route(Guid id) => new() { ["id"] = id.ToString("D") };
}
