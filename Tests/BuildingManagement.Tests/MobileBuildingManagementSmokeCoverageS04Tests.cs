using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Smoke coverage for the S04 harness: proves that the mapped mobile endpoint delegates
/// run end to end against the in-memory services before the focused behavior tests rely on it.
/// </summary>
public sealed class MobileBuildingManagementSmokeCoverageS04Tests
{
    [Fact]
    public async Task Admin_can_read_the_building_management_structure()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = new Building
        {
            Id = MobileBuildingManagementHarnessCoverageS04.BuildingId,
            Name = "S04 Building",
            BuildingNumber = "S04-1",
            Floors = [new Floor { Id = MobileBuildingManagementHarnessCoverageS04.FloorId, Label = "Ground", Order = 0 }],
            Apartments =
            [
                new Apartment
                {
                    Id = MobileBuildingManagementHarnessCoverageS04.ApartmentId,
                    FloorId = MobileBuildingManagementHarnessCoverageS04.FloorId,
                    Number = 1, Owner = "Owner", Phone = "01000000001"
                }
            ]
        };

        var response = await harness.InvokeAsync("GET", "/api/v1/mobile/building-management");

        Assert.Equal(200, response.Status);
        Assert.Contains("S04 Building", response.Body, StringComparison.Ordinal);
        Assert.Contains(MobileBuildingManagementHarnessCoverageS04.ApartmentId, response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Anonymous_request_is_unauthorized()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var response = await harness.InvokeAsync(
            "GET", "/api/v1/mobile/building-management",
            user: MobileBuildingManagementHarnessCoverageS04.CreatePrincipal(authenticated: false));

        Assert.Equal(401, response.Status);
    }
}
