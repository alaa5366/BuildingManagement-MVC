using System.Net;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the mobile DVR update endpoint in <c>MobileApiRegistration.Media1.cs</c>:
/// ownership and payload guards, stream reconciliation for active and deactivated devices,
/// and the pending-sync fallbacks when MediaMTX or the stored credential is unavailable.
/// </summary>
public sealed class MobileMediaDvrMutationCoverageS01Tests
{
    private const string DvrRoute = "/api/v1/mobile/media/dvrs/{id}";

    private static MobileDvrUpdateRequest ValidRequest(bool isActive = true) =>
        new("Gate DVR", MobileMediaHarnessCoverageS01.DvrHost, MobileMediaHarnessCoverageS01.DvrPort,
            "Hikvision", "admin", null, isActive);

    private static async Task<(int Status, string Body)> UpdateAsync(
        MobileMediaHarnessCoverageS01 harness, string deviceId, MobileDvrUpdateRequest request) =>
        await harness.InvokeAsync("PUT", DvrRoute.Replace("{id}", deviceId, StringComparison.Ordinal),
            harness.CreatePrincipal(), request);

    [Fact]
    public async Task Updating_an_unknown_dvr_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await UpdateAsync(harness, Guid.NewGuid().ToString("N"), ValidRequest());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Updating_a_dvr_owned_by_another_building_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(buildingId: "another-building");

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Updating_a_dvr_rejects_every_invalid_field()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        var invalidRequests = new[]
        {
            ValidRequest() with { Name = "" },
            ValidRequest() with { Name = new string('n', 121) },
            ValidRequest() with { IpAddress = "8.8.8.8" },
            ValidRequest() with { Port = 0 },
            ValidRequest() with { Brand = new string('b', 61) },
            ValidRequest() with { Username = new string('u', 121) },
            ValidRequest() with { NewPassword = new string('p', 513) }
        };

        foreach (var request in invalidRequests)
        {
            var response = await UpdateAsync(harness, harness.DeviceIdText, request);
            Assert.Equal(400, response.Status);
            Assert.Contains("invalid_dvr_data", response.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Updating_an_active_dvr_reconciles_active_camera_streams()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":true", response.Body, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"saved\"", response.Body, StringComparison.Ordinal);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains($"cam_{harness.CameraIdText}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deactivating_a_dvr_removes_camera_streams()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest(isActive: false));

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":true", response.Body, StringComparison.Ordinal);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains("v3/config/paths/delete/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Updating_a_dvr_without_active_cameras_skips_stream_reconciliation()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(cameraActive: false);

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":true", response.Body, StringComparison.Ordinal);
        Assert.Empty(harness.MediaHandler.Requests);
    }

    [Fact]
    public async Task Updating_a_dvr_reports_pending_sync_when_mediamtx_fails()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");
        harness.MediaHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("saved_media_sync_pending", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_a_dvr_reports_pending_sync_when_the_credential_is_missing()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await UpdateAsync(harness, harness.DeviceIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("saved_media_sync_pending", response.Body, StringComparison.Ordinal);
        Assert.Empty(harness.MediaHandler.Requests);
    }
}
