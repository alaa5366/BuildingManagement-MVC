using BuildingManagement.Mobile.Contracts;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the mobile DVR inventory endpoints in
/// <c>MobileApiRegistration.Media1.cs</c>: the authorization guard chain, payload validation
/// of DVR creation and the persistence/conflict outcomes, served through an in-memory host.
/// </summary>
public sealed class MobileMediaDvrInventoryCoverageS01Tests
{
    private const string DvrRoute = "/api/v1/mobile/media/dvrs";

    [Fact]
    public async Task Dvr_inventory_rejects_anonymous_requests()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.GetAsync(DvrRoute, harness.CreateAnonymousPrincipal());

        Assert.Equal(401, response.Status);
    }

    [Fact]
    public async Task Dvr_inventory_is_forbidden_for_impersonated_admin()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.GetAsync(DvrRoute, harness.CreatePrincipal(impersonated: true));

        Assert.Equal(403, response.Status);
    }

    [Fact]
    public async Task Dvr_inventory_returns_devices_with_their_cameras()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await harness.GetAsync(DvrRoute, harness.CreatePrincipal());

        Assert.Equal(200, response.Status);
        Assert.Contains("Gate DVR", response.Body, StringComparison.Ordinal);
        Assert.Contains("Lobby", response.Body, StringComparison.Ordinal);
        Assert.Contains("Hikvision", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Dvr_inventory_returns_an_empty_list_when_the_building_has_no_devices()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.GetAsync(DvrRoute, harness.CreatePrincipal());

        Assert.Equal(200, response.Status);
        Assert.Contains("\"items\":[]", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Creating_a_dvr_rejects_every_invalid_field()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        var invalidRequests = new[]
        {
            new MobileDvrCreateRequest("", "192.168.10.20", 554, "Hikvision", "admin", "secret"),
            new MobileDvrCreateRequest(new string('n', 121), "192.168.10.20", 554, "Hikvision", "admin", "secret"),
            new MobileDvrCreateRequest("DVR", "8.8.8.8", 554, "Hikvision", "admin", "secret"),
            new MobileDvrCreateRequest("DVR", "192.168.10.20", 0, "Hikvision", "admin", "secret"),
            new MobileDvrCreateRequest("DVR", "192.168.10.20", 554, new string('b', 61), "admin", "secret"),
            new MobileDvrCreateRequest("DVR", "192.168.10.20", 554, "Hikvision", new string('u', 121), "secret"),
            new MobileDvrCreateRequest("DVR", "192.168.10.20", 554, "Hikvision", "admin", new string('p', 513))
        };

        foreach (var request in invalidRequests)
        {
            var response = await harness.InvokeAsync("POST", DvrRoute, harness.CreatePrincipal(), request);
            Assert.Equal(400, response.Status);
            Assert.Contains("invalid_dvr_data", response.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Creating_a_dvr_persists_the_device_and_returns_its_dto()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        var request = new MobileDvrCreateRequest(
            "  Roof DVR  ", "192.168.10.30", 8554, "Dahua", "operator", "secret");

        var response = await harness.InvokeAsync("POST", DvrRoute, harness.CreatePrincipal(), request);

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("Roof DVR", response.Body, StringComparison.Ordinal);
        await using var db = await harness.Factory.CreateDbContextAsync();
        var device = await db.MediaDevices.SingleAsync();
        Assert.Equal("Roof DVR", device.Name);
        Assert.Equal("Dahua", device.Brand);
    }

    [Fact]
    public async Task Creating_a_duplicate_dvr_returns_conflict()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        var request = new MobileDvrCreateRequest(
            "Duplicate", MobileMediaHarnessCoverageS01.DvrHost, MobileMediaHarnessCoverageS01.DvrPort,
            "Hikvision", "admin", "secret");

        var response = await harness.InvokeAsync("POST", DvrRoute, harness.CreatePrincipal(), request);

        Assert.Equal(409, response.Status);
        Assert.Contains("media-device-already-exists", response.Body, StringComparison.Ordinal);
    }
}
