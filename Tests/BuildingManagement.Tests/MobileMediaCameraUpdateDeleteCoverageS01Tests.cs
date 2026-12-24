using System.Net;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the mobile camera update and delete endpoints in
/// <c>MobileApiRegistration.Media1.cs</c>: camera ownership guards, payload validation,
/// channel conflicts, stream reconciliation/removal and the MediaMTX failure fallbacks.
/// </summary>
public sealed class MobileMediaCameraUpdateDeleteCoverageS01Tests
{
    private const string CameraRoute = "/api/v1/mobile/media/dvrs/{id}/cameras/{cameraId}";

    private static string PathFor(string deviceId, string cameraId) =>
        CameraRoute.Replace("{id}", deviceId, StringComparison.Ordinal)
            .Replace("{cameraId}", cameraId, StringComparison.Ordinal);

    private static MobileCameraUpdateRequest ValidRequest(bool isActive = true) =>
        new("Lobby", 1, "Streaming/Channels/101", isActive);

    private static async Task<(int Status, string Body)> UpdateAsync(
        MobileMediaHarnessCoverageS01 harness, string deviceId, string cameraId, MobileCameraUpdateRequest request) =>
        await harness.InvokeAsync("PUT", PathFor(deviceId, cameraId), harness.CreatePrincipal(), request);

    [Fact]
    public async Task Updating_an_unknown_camera_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await UpdateAsync(harness, Guid.NewGuid().ToString("N"),
            Guid.NewGuid().ToString("N"), ValidRequest());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Updating_a_camera_owned_by_another_building_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(buildingId: "another-building");

        var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText, ValidRequest());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Updating_a_camera_through_the_wrong_dvr_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await UpdateAsync(harness, Guid.NewGuid().ToString("N"),
            harness.CameraIdText, ValidRequest());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Updating_a_camera_rejects_every_invalid_field()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        var invalidRequests = new[]
        {
            ValidRequest() with { Name = "" },
            ValidRequest() with { Name = new string('n', 121) },
            ValidRequest() with { Channel = 0 },
            ValidRequest() with { Channel = 257 },
            ValidRequest() with { RtspPath = new string('r', 257) },
            ValidRequest() with { RtspPath = "../secrets" }
        };

        foreach (var request in invalidRequests)
        {
            var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText, request);
            Assert.Equal(400, response.Status);
            Assert.Contains("invalid_camera_data", response.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Updating_an_active_camera_reconciles_its_stream()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");

        var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":true", response.Body, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"camera_updated\"", response.Body, StringComparison.Ordinal);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains("v3/config/paths/replace/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deactivating_a_camera_removes_its_stream()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");

        var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText,
            ValidRequest(isActive: false));

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains("v3/config/paths/delete/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Updating_a_camera_reports_pending_sync_when_mediamtx_fails()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");
        harness.MediaHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("camera_updated_media_sync_pending", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_a_camera_reports_pending_sync_when_the_credential_is_missing()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await UpdateAsync(harness, harness.DeviceIdText, harness.CameraIdText, ValidRequest());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("camera_updated_media_sync_pending", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Updating_a_camera_to_a_channel_already_in_use_returns_conflict()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        var secondCamera = await harness.AddCameraAsync(channel: 2);

        var response = await UpdateAsync(harness, harness.DeviceIdText, secondCamera.ToString("N"),
            ValidRequest() with { Channel = 1 });

        Assert.Equal(409, response.Status);
        Assert.Contains("camera-channel-already-exists", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Deleting_an_unknown_camera_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.InvokeAsync("DELETE",
            PathFor(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N")), harness.CreatePrincipal());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Deleting_a_camera_removes_its_stream()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await harness.InvokeAsync("DELETE",
            PathFor(harness.DeviceIdText, harness.CameraIdText), harness.CreatePrincipal());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"mediaRemoved\":true", response.Body, StringComparison.Ordinal);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains("v3/config/paths/delete/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Deleting_a_camera_reports_media_removal_failure()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        harness.MediaHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var response = await harness.InvokeAsync("DELETE",
            PathFor(harness.DeviceIdText, harness.CameraIdText), harness.CreatePrincipal());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"mediaRemoved\":false", response.Body, StringComparison.Ordinal);
    }
}
