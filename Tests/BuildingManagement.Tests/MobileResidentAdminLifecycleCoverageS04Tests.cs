using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S04 coverage for the resident lifecycle endpoints: moving a resident to another apartment
/// (target validation and conflicts) and enabling/disabling a resident account (action
/// validation, verified-account requirement and the persisted access change).
/// </summary>
public sealed class MobileResidentAdminLifecycleCoverageS04Tests
{
    private const string MoveRoute = "/api/v1/mobile/admin/residents/{id}/move";
    private const string StatusRoute = "/api/v1/mobile/admin/residents/{id}/status";

    [Fact]
    public async Task Resident_move_moves_the_occupancy_to_the_target_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness);

        var response = await harness.InvokeAsync("POST", MoveRoute,
            new { targetApartmentId = MobileBuildingManagementHarnessCoverageS04.TargetApartmentId },
            routeValues: Route(occupancyId));

        Assert.Equal(200, response.Status);
        using var document = JsonDocument.Parse(response.Body);
        Assert.Equal(MobileBuildingManagementHarnessCoverageS04.TargetApartmentId,
            document.RootElement.GetProperty("apartmentId").GetString());
        await using var db = harness.DbFactory.CreateDbContext();
        Assert.True(await db.ApartmentOccupancies.AnyAsync(item =>
            item.OccupancyId == Guid.Parse(document.RootElement.GetProperty("residentId").GetString()!) &&
            item.ApartmentId == MobileBuildingManagementHarnessCoverageS04.TargetApartmentId));
    }

    [Fact]
    public async Task Resident_move_validates_the_target()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness);

        var emptyTarget = await harness.InvokeAsync("POST", MoveRoute,
            new { targetApartmentId = "" }, routeValues: Route(occupancyId));
        var oversizedTarget = await harness.InvokeAsync("POST", MoveRoute,
            new { targetApartmentId = new string('t', 129) }, routeValues: Route(occupancyId));
        var missingApartment = await harness.InvokeAsync("POST", MoveRoute,
            new { targetApartmentId = "missing-apartment" }, routeValues: Route(occupancyId));

        Assert.Equal(400, emptyTarget.Status);
        Assert.Equal(400, oversizedTarget.Status);
        Assert.Equal(409, missingApartment.Status);
        Assert.Contains("target-apartment-not-found", missingApartment.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Resident_move_returns_not_found_for_an_unknown_or_foreign_resident()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var foreignOccupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, buildingId: "other-building");
        var body = new { targetApartmentId = MobileBuildingManagementHarnessCoverageS04.TargetApartmentId };

        var unknown = await harness.InvokeAsync("POST", MoveRoute, body,
            routeValues: Route(Guid.Parse("55555555-5555-5555-5555-555555555555")));
        var foreign = await harness.InvokeAsync("POST", MoveRoute, body, routeValues: Route(foreignOccupancyId));

        Assert.Equal(404, unknown.Status);
        Assert.Equal(404, foreign.Status);
    }

    [Fact]
    public async Task Resident_status_disables_then_enables_the_account()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness);

        var disabled = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "DISABLE", reason = "policy" }, routeValues: Route(occupancyId));
        Assert.Equal(200, disabled.Status);
        Assert.True(JsonDocument.Parse(disabled.Body).RootElement.GetProperty("isDisabled").GetBoolean());
        await using (var db = harness.DbFactory.CreateDbContext())
            Assert.False(await db.UserRoleAssignments.AnyAsync(item => item.RevokedAtUtc == null && item.RoleKey == "resident"));

        var enabled = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "enable", reason = "" }, routeValues: Route(occupancyId));
        Assert.Equal(200, enabled.Status);
        Assert.False(JsonDocument.Parse(enabled.Body).RootElement.GetProperty("isDisabled").GetBoolean());
        await using (var db = harness.DbFactory.CreateDbContext())
            Assert.True(await db.UserRoleAssignments.AnyAsync(item => item.RevokedAtUtc == null && item.RoleKey == "resident"));
    }

    [Fact]
    public async Task Resident_status_rejects_invalid_actions_and_reasons()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var occupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness);

        var invalidAction = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "bogus" }, routeValues: Route(occupancyId));
        var longReason = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "disable", reason = new string('r', 501) }, routeValues: Route(occupancyId));

        Assert.Equal(400, invalidAction.Status);
        Assert.Equal(400, longReason.Status);
    }

    [Fact]
    public async Task Resident_status_requires_a_verified_account()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var pendingOccupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, accountStatus: 0);
        var noAccountOccupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, accountStatus: null);

        var pending = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "disable" }, routeValues: Route(pendingOccupancyId));
        var noAccount = await harness.InvokeAsync("PATCH", StatusRoute,
            new { action = "disable" }, routeValues: Route(noAccountOccupancyId));

        Assert.Equal(409, pending.Status);
        Assert.Equal(409, noAccount.Status);
    }

    [Fact]
    public async Task Resident_status_returns_not_found_for_an_unknown_or_foreign_resident()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var foreignOccupancyId = await MobileResidentSeedCoverageS04.SeedAsync(harness, buildingId: "other-building");

        var unknown = await harness.InvokeAsync("PATCH", StatusRoute, new { action = "disable" },
            routeValues: Route(Guid.Parse("55555555-5555-5555-5555-555555555555")));
        var foreign = await harness.InvokeAsync("PATCH", StatusRoute, new { action = "disable" },
            routeValues: Route(foreignOccupancyId));

        Assert.Equal(404, unknown.Status);
        Assert.Equal(404, foreign.Status);
    }

    private static Dictionary<string, string> Route(Guid id) => new() { ["id"] = id.ToString("D") };
}
