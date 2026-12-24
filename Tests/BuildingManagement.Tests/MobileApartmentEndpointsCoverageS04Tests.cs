using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S04 coverage for the mobile apartment endpoints: status transitions (open/close/disable/enable,
/// conflicts and invalid actions), aggregate persistence, notification failure tolerance, and the
/// validation and concurrency guards of the apartment update endpoint.
/// </summary>
public sealed class MobileApartmentEndpointsCoverageS04Tests
{
    private const string StatusRoute = "/api/v1/mobile/building-management/apartments/{apartmentId}/status";
    private const string UpdateRoute = "/api/v1/mobile/building-management/apartments/{apartmentId}";

    private static Dictionary<string, string> ApartmentRoute() => new()
    {
        ["apartmentId"] = MobileBuildingManagementHarnessCoverageS04.ApartmentId
    };

    [Fact]
    public async Task Status_open_reopens_a_closed_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        apartment.Closed = true;
        apartment.CloseDate = "old-close";
        harness.BuildingStore.Building = building;

        var response = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "OPEN", reason = "fixed" }, routeValues: ApartmentRoute());

        Assert.Equal(200, response.Status);
        Assert.False(apartment.Closed);
        Assert.Null(apartment.CloseDate);
        Assert.Equal(1, harness.BuildingStore.SaveCount);
        Assert.Contains("apartment.opened", harness.Audit.Entries.Select(entry => entry.Action));
        Assert.Contains("\"isClosed\":false", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_close_closes_an_open_apartment_and_appends_the_reason()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        apartment.Closed = false;
        apartment.Notes = "existing";
        harness.BuildingStore.Building = building;

        var response = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "close", reason = "leak" }, routeValues: ApartmentRoute());

        Assert.Equal(200, response.Status);
        Assert.True(apartment.Closed);
        Assert.Equal("existing\nleak", apartment.Notes);
        Assert.NotNull(apartment.CloseDate);
        Assert.Contains("apartment.closed", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Status_disable_then_enable_round_trips()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        harness.BuildingStore.Building = building;

        var disable = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "disable", reason = "maintenance" }, routeValues: ApartmentRoute());
        Assert.Equal(200, disable.Status);
        Assert.True(apartment.Disabled);
        Assert.Equal("maintenance", apartment.DisabledReason);

        var enable = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "enable", reason = "" }, routeValues: ApartmentRoute());
        Assert.Equal(200, enable.Status);
        Assert.False(apartment.Disabled);
        Assert.Equal("", apartment.DisabledReason);
        Assert.Contains("apartment.disabled", harness.Audit.Entries.Select(entry => entry.Action));
        Assert.Contains("apartment.enabled", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Status_with_an_unchanged_state_returns_conflict()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        apartment.Closed = false;
        apartment.Disabled = false;
        harness.BuildingStore.Building = building;

        var openWhenOpen = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "open" }, routeValues: ApartmentRoute());
        var enableWhenEnabled = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "enable" }, routeValues: ApartmentRoute());

        apartment.Closed = true;
        apartment.Disabled = true;
        var closeWhenClosed = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "close" }, routeValues: ApartmentRoute());
        var disableWhenDisabled = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "disable" }, routeValues: ApartmentRoute());

        Assert.Equal(409, openWhenOpen.Status);
        Assert.Equal(409, enableWhenEnabled.Status);
        Assert.Equal(409, closeWhenClosed.Status);
        Assert.Equal(409, disableWhenDisabled.Status);
        Assert.Equal(0, harness.BuildingStore.SaveCount);
    }

    [Fact]
    public async Task Status_with_an_invalid_action_returns_bad_request()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();

        var response = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "bogus" }, routeValues: ApartmentRoute());

        Assert.Equal(400, response.Status);
        Assert.Contains("invalid_apartment_action", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Status_returns_not_found_for_an_unknown_building_or_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();

        var unknownBuilding = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "open" }, routeValues: ApartmentRoute());
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var unknownApartment = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "open" },
            routeValues: new Dictionary<string, string> { ["apartmentId"] = "missing-apartment" });

        Assert.Equal(404, unknownBuilding.Status);
        Assert.Equal(404, unknownApartment.Status);
    }

    [Fact]
    public async Task Status_still_returns_ok_when_the_notification_cannot_be_created()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var unseededApartment = new BuildingManagementMvc.Models.Apartment
        {
            Id = "apt-s04-unseeded", FloorId = MobileBuildingManagementHarnessCoverageS04.FloorId,
            Number = 3, Closed = true
        };
        building.Apartments.Add(unseededApartment);
        harness.BuildingStore.Building = building;

        var response = await harness.InvokeAsync(
            "PATCH", StatusRoute, new { action = "open" },
            routeValues: new Dictionary<string, string> { ["apartmentId"] = unseededApartment.Id });

        Assert.Equal(200, response.Status);
        Assert.Contains("apartment.opened", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Update_persists_the_changed_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var building = MobileBuildingSeedCoverageS04.CreateDefault();
        var apartment = building.Apartments[0];
        harness.BuildingStore.Building = building;

        var response = await harness.InvokeAsync("PUT", UpdateRoute, new
        {
            owner = "  New Owner  ", label = "  A-1  ", monthlyFee = 123m, notes = "notes", email = "owner@example.test"
        }, routeValues: ApartmentRoute());

        Assert.Equal(200, response.Status);
        Assert.Equal("New Owner", apartment.Owner);
        Assert.Equal("A-1", apartment.Label);
        Assert.Equal(123m, apartment.MonthlyFee);
        Assert.Equal("owner@example.test", apartment.Email);
        Assert.Contains("apartment.updated", harness.Audit.Entries.Select(entry => entry.Action));
    }

    [Fact]
    public async Task Update_rejects_every_invalid_field_boundary()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var invalidBodies = new object[]
        {
            new { owner = "", label = "L", monthlyFee = 1m, notes = "", email = "" },
            new { owner = new string('o', 161), label = "L", monthlyFee = 1m, notes = "", email = "" },
            new { owner = "Owner", label = new string('l', 121), monthlyFee = 1m, notes = "", email = "" },
            new { owner = "Owner", label = "L", monthlyFee = -1m, notes = "", email = "" },
            new { owner = "Owner", label = "L", monthlyFee = 100000001m, notes = "", email = "" },
            new { owner = "Owner", label = "L", monthlyFee = 1m, notes = new string('n', 2001), email = "" },
            new { owner = "Owner", label = "L", monthlyFee = 1m, notes = "", email = new string('e', 255) }
        };

        foreach (var body in invalidBodies)
        {
            var response = await harness.InvokeAsync("PUT", UpdateRoute, body, routeValues: ApartmentRoute());
            Assert.Equal(400, response.Status);
        }

        Assert.Equal(0, harness.BuildingStore.SaveCount);
    }

    [Fact]
    public async Task Update_returns_not_found_for_an_unknown_building_or_apartment()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var body = new { owner = "Owner", label = "L", monthlyFee = 1m, notes = "", email = "" };

        var unknownBuilding = await harness.InvokeAsync("PUT", UpdateRoute, body, routeValues: ApartmentRoute());
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var unknownApartment = await harness.InvokeAsync("PUT", UpdateRoute, body,
            routeValues: new Dictionary<string, string> { ["apartmentId"] = "missing-apartment" });

        Assert.Equal(404, unknownBuilding.Status);
        Assert.Equal(404, unknownApartment.Status);
    }

    [Fact]
    public async Task Update_returns_conflict_when_saving_races_another_change()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        harness.BuildingStore.SaveException = new DbUpdateConcurrencyException();

        var response = await harness.InvokeAsync("PUT", UpdateRoute,
            new { owner = "Owner", label = "L", monthlyFee = 1m, notes = "", email = "" },
            routeValues: ApartmentRoute());

        Assert.Equal(409, response.Status);
        Assert.Contains("building_changed_retry", response.Body, StringComparison.Ordinal);
    }
}
