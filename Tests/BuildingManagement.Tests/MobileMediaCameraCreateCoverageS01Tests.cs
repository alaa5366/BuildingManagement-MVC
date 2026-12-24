using System.Net;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the mobile "add camera" endpoint in <c>MobileApiRegistration.Media1.cs</c>:
/// device ownership guards, camera payload validation, stream provisioning on an active DVR
/// and the pending-sync fallbacks when MediaMTX or the stored credential is unavailable.
/// </summary>
public sealed class MobileMediaCameraCreateCoverageS01Tests
{
    private const string CamerasRoute = "/api/v1/mobile/media/dvrs/{id}/cameras";

    private static string PathFor(string deviceId) =>
        CamerasRoute.Replace("{id}", deviceId, StringComparison.Ordinal);

    [Fact]
    public async Task Adding_a_camera_to_an_unknown_dvr_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.InvokeAsync("POST", PathFor(Guid.NewGuid().ToString("N")),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Camera", 1, null));

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Adding_a_camera_to_a_dvr_in_another_building_returns_not_found()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(buildingId: "another-building");

        var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Camera", 1, null));

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Adding_a_camera_to_an_inactive_dvr_returns_conflict()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(deviceActive: false);

        var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Camera", 1, null));

        Assert.Equal(409, response.Status);
        Assert.Contains("dvr_inactive", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_a_camera_rejects_every_invalid_field()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        var invalidRequests = new[]
        {
            new MobileCameraCreateRequest("", 1, null),
            new MobileCameraCreateRequest(new string('n', 121), 1, null),
            new MobileCameraCreateRequest("Camera", 0, null),
            new MobileCameraCreateRequest("Camera", 257, null),
            new MobileCameraCreateRequest("Camera", 1, new string('r', 257)),
            new MobileCameraCreateRequest("Camera", 1, "../secrets")
        };

        foreach (var request in invalidRequests)
        {
            var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
                harness.CreatePrincipal(), request);
            Assert.Equal(400, response.Status);
            Assert.Contains("invalid_camera_data", response.Body, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Adding_a_camera_to_an_active_dvr_provisions_the_stream()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");

        var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Parking", 3, null));

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":true", response.Body, StringComparison.Ordinal);
        Assert.Contains("\"message\":\"camera_added\"", response.Body, StringComparison.Ordinal);
        Assert.Contains("Parking", response.Body, StringComparison.Ordinal);
        Assert.Contains(harness.MediaHandler.Requests, request =>
            request.RequestUri!.AbsolutePath.Contains("v3/config/paths/replace/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Adding_a_camera_reports_pending_sync_when_mediamtx_fails()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.AddCredentialAsync("secret");
        harness.MediaHandler.Responder = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

        var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Parking", 3, null));

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("camera_added_media_sync_pending", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Adding_a_camera_reports_pending_sync_when_the_credential_is_missing()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await harness.InvokeAsync("POST", PathFor(harness.DeviceIdText),
            harness.CreatePrincipal(), new MobileCameraCreateRequest("Parking", 3, null));

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"success\":false", response.Body, StringComparison.Ordinal);
        Assert.Contains("camera_added_media_sync_pending", response.Body, StringComparison.Ordinal);
        Assert.Empty(harness.MediaHandler.Requests);
    }
}
