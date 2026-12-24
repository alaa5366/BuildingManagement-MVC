using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the anonymous floor/apartment lookups of AccountController:
/// missing identifiers and unknown buildings return an empty JSON list, while a
/// known building returns only its open apartments for the requested floor.
/// </summary>
public sealed class AccountLookupCoverageS20Tests
{
    [Fact]
    public async Task GetFloors_WithAnEmptyBuildingId_ReturnsAnEmptyList()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().GetFloors("");

        var items = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<JsonResult>(result).Value);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetFloors_WithAnUnknownBuilding_ReturnsAnEmptyList()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().GetFloors("missing-building");

        var items = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<JsonResult>(result).Value);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetFloors_WithAKnownBuilding_ReturnsItsFloors()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();

        var result = await harness.CreateController().GetFloors(
            AccountControllerHarnessCoverageS20.BuildingId);

        var json = Assert.IsType<JsonResult>(result);
        var items = Assert.IsAssignableFrom<IEnumerable<object>>(json.Value);
        Assert.Single(items);
        var text = JsonSerializer.Serialize(json.Value);
        Assert.Contains("\"id\":\"floor-1\"", text);
        Assert.Contains("\"order\":1", text);
    }

    [Fact]
    public async Task GetApartments_WithoutAFloorId_ReturnsAnEmptyList()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().GetApartments(
            AccountControllerHarnessCoverageS20.BuildingId, "");

        var items = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<JsonResult>(result).Value);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetApartments_WithAnUnknownBuilding_ReturnsAnEmptyList()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().GetApartments("missing-building", "floor-1");

        var items = Assert.IsAssignableFrom<IEnumerable<object>>(Assert.IsType<JsonResult>(result).Value);
        Assert.Empty(items);
    }

    [Fact]
    public async Task GetApartments_WithAKnownBuilding_ExcludesClosedAndOtherFloorApartments()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        await using (var db = harness.Factory.CreateDbContext())
        {
            db.Floors.Add(new FloorEntity
            {
                BuildingId = AccountControllerHarnessCoverageS20.BuildingId,
                Id = "floor-2",
                Label = "First",
                SortOrder = 2
            });
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = AccountControllerHarnessCoverageS20.BuildingId,
                Id = "apt-closed",
                FloorId = AccountControllerHarnessCoverageS20.FloorId,
                Number = 102,
                IsClosed = true
            });
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = AccountControllerHarnessCoverageS20.BuildingId,
                Id = "apt-other-floor",
                FloorId = "floor-2",
                Number = 201
            });
            await db.SaveChangesAsync();
        }

        var result = await harness.CreateController().GetApartments(
            AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.FloorId);

        var json = Assert.IsType<JsonResult>(result);
        var items = Assert.IsAssignableFrom<IEnumerable<object>>(json.Value);
        Assert.Single(items);
        var text = JsonSerializer.Serialize(json.Value);
        Assert.Contains("\"id\":\"apt-1\"", text);
        Assert.DoesNotContain("apt-closed", text);
        Assert.DoesNotContain("apt-other-floor", text);
    }
}
