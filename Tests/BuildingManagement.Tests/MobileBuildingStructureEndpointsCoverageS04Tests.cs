using System.Text.Json;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// S04 coverage for the building-structure endpoints: the structure read (floor labels and
/// ordering), floor creation validation, and the soft-delete/restore lifecycle of floors and
/// apartments together with the audit entries they emit.
/// </summary>
public sealed class MobileBuildingStructureEndpointsCoverageS04Tests
{
    private const string ReadRoute = "/api/v1/mobile/building-management";
    private const string FloorsRoute = "/api/v1/mobile/building-management/floors";
    private const string ApartmentRoute = "/api/v1/mobile/building-management/apartments/{apartmentId}";
    private const string ApartmentRestoreRoute = "/api/v1/mobile/building-management/apartments/{apartmentId}/restore";
    private const string FloorRoute = "/api/v1/mobile/building-management/floors/{floorId}";
    private const string FloorRestoreRoute = "/api/v1/mobile/building-management/floors/{floorId}/restore";

    private static Dictionary<string, string> ApartmentValue() => new()
    {
        ["apartmentId"] = MobileBuildingManagementHarnessCoverageS04.ApartmentId
    };

    private static Dictionary<string, string> FloorValue() => new()
    {
        ["floorId"] = MobileBuildingManagementHarnessCoverageS04.FloorId
    };

    [Fact]
    public async Task Read_orders_floors_and_apartments_and_labels_each_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = new Building
        {
            Id = MobileBuildingManagementHarnessCoverageS04.BuildingId,
            Name = "S04 Building",
            Floors =
            [
                new Floor { Id = "floor-upper", Label = "Upper", Order = 1 },
                new Floor { Id = "floor-ground", Label = "Ground", Order = 0 }
            ],
            Apartments =
            [
                new Apartment { Id = "apt-upper", FloorId = "floor-upper", Number = 5 },
                new Apartment { Id = "apt-ground", FloorId = "floor-ground", Number = 9 },
                new Apartment { Id = "apt-orphan", FloorId = "floor-missing", Number = 1 }
            ]
        };

        var response = await harness.InvokeAsync("GET", ReadRoute);

        Assert.Equal(200, response.Status);
        using var document = JsonDocument.Parse(response.Body);
        var floors = document.RootElement.GetProperty("floors");
        Assert.Equal("Ground", floors[0].GetProperty("label").GetString());
        Assert.Equal("Upper", floors[1].GetProperty("label").GetString());
        Assert.Equal(1, floors[1].GetProperty("apartmentCount").GetInt32());
        var apartments = document.RootElement.GetProperty("apartments");
        Assert.Equal("apt-ground", apartments[0].GetProperty("id").GetString());
        Assert.Equal("apt-upper", apartments[1].GetProperty("id").GetString());
        Assert.Equal("apt-orphan", apartments[2].GetProperty("id").GetString());
        Assert.Equal("Ground", apartments[0].GetProperty("floorLabel").GetString());
        Assert.Equal("", apartments[2].GetProperty("floorLabel").GetString());
    }

    [Fact]
    public async Task Read_returns_not_found_when_the_building_is_missing()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var response = await harness.InvokeAsync("GET", ReadRoute);

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Floor_create_adds_a_floor_and_audits_it()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        harness.BuildingStore.Building = building;

        var response = await harness.InvokeAsync("POST", FloorsRoute, new { label = "  New Floor  " });

        Assert.Equal(200, response.Status);
        Assert.Contains(building.Floors, floor => floor.Label == "New Floor");
        Assert.Equal(1, harness.BuildingStore.SaveCount);
        Assert.Contains("floor.created", harness.Audit.Entries.Select(entry => entry.Action));
        using var document = JsonDocument.Parse(response.Body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("floorId").GetString()));
    }

    [Fact]
    public async Task Floor_create_rejects_an_empty_or_oversized_label()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        object?[] invalidBodies = [new { label = "" }, new { label = "   " }, new { label = (string?)null },
            new { label = new string('l', 81) }];

        foreach (var body in invalidBodies)
        {
            var response = await harness.InvokeAsync("POST", FloorsRoute, body);
            Assert.Equal(400, response.Status);
        }

        Assert.Equal(0, harness.BuildingStore.SaveCount);
    }

    [Fact]
    public async Task Apartment_delete_and_restore_round_trip()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        harness.BuildingStore.Building = building;

        var deleted = await harness.InvokeAsync("DELETE", ApartmentRoute, routeValues: ApartmentValue());
        Assert.Equal(200, deleted.Status);
        Assert.True(apartment.Deleted);
        Assert.True(apartment.Closed);
        Assert.Contains("apartment.deleted", harness.Audit.Entries.Select(entry => entry.Action));

        var restored = await harness.InvokeAsync("POST", ApartmentRestoreRoute, routeValues: ApartmentValue());
        Assert.Equal(200, restored.Status);
        Assert.False(apartment.Deleted);
        Assert.False(apartment.Closed);
        Assert.Contains("apartment.restored", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Apartment_delete_and_restore_return_not_found_for_an_unknown_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var missing = new Dictionary<string, string> { ["apartmentId"] = "missing-apartment" };

        var deleted = await harness.InvokeAsync("DELETE", ApartmentRoute, routeValues: missing);
        var restored = await harness.InvokeAsync("POST", ApartmentRestoreRoute, routeValues: missing);

        Assert.Equal(404, deleted.Status);
        Assert.Equal(404, restored.Status);
    }

    [Fact]
    public async Task Floor_delete_and_restore_round_trip_covers_its_apartments()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var floor = building.Floors[0];
        harness.BuildingStore.Building = building;

        var deleted = await harness.InvokeAsync("DELETE", FloorRoute, routeValues: FloorValue());
        Assert.Equal(200, deleted.Status);
        Assert.True(floor.Deleted);
        Assert.All(building.Apartments, apartment => Assert.True(apartment.Deleted));
        Assert.Contains("floor.deleted", harness.Audit.Entries.Select(entry => entry.Action));

        var restored = await harness.InvokeAsync("POST", FloorRestoreRoute, routeValues: FloorValue());
        Assert.Equal(200, restored.Status);
        Assert.False(floor.Deleted);
        Assert.All(building.Apartments, apartment => Assert.False(apartment.Deleted));
        Assert.Contains("floor.restored", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Floor_delete_and_restore_return_not_found_for_an_unknown_floor()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var missing = new Dictionary<string, string> { ["floorId"] = "missing-floor" };

        var deleted = await harness.InvokeAsync("DELETE", FloorRoute, routeValues: missing);
        var restored = await harness.InvokeAsync("POST", FloorRestoreRoute, routeValues: missing);

        Assert.Equal(404, deleted.Status);
        Assert.Equal(404, restored.Status);
    }

    [Fact]
    public async Task Floor_delete_and_restore_return_not_found_when_the_building_is_missing()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var deleted = await harness.InvokeAsync("DELETE", FloorRoute, routeValues: FloorValue());
        var restored = await harness.InvokeAsync("POST", FloorRestoreRoute, routeValues: FloorValue());

        Assert.Equal(404, deleted.Status);
        Assert.Equal(404, restored.Status);
    }
}
