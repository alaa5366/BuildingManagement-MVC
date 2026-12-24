namespace BuildingManagement.Tests;

/// <summary>
/// S01 coverage for the mobile HLS entry endpoint in <c>MobileApiRegistration.Media2.cs</c>:
/// the context guard, camera/device activity guards, building scoping, the DVR feature gate,
/// the stream-server configuration guard and the successful stream-token response.
/// </summary>
public sealed class MobileMediaHlsCoverageS01Tests
{
    private const string HlsRoute = "/api/v1/mobile/media/cameras/{cameraId}/hls";

    private static string PathFor(string cameraId) =>
        HlsRoute.Replace("{cameraId}", cameraId, StringComparison.Ordinal);

    [Fact]
    public async Task Hls_entry_rejects_anonymous_requests()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.GetAsync(PathFor(Guid.NewGuid().ToString("N")),
            harness.CreateAnonymousPrincipal());

        Assert.Equal(401, response.Status);
    }

    [Fact]
    public async Task Hls_entry_returns_not_found_for_an_unknown_camera()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();

        var response = await harness.GetAsync(PathFor(Guid.NewGuid().ToString("N")), harness.CreatePrincipal());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Hls_entry_returns_not_found_for_an_inactive_camera()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(cameraActive: false);

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Hls_entry_returns_not_found_for_an_inactive_device()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(deviceActive: false);

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.Equal(404, response.Status);
    }

    [Fact]
    public async Task Hls_entry_is_forbidden_when_the_camera_belongs_to_another_building()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync(buildingId: "another-building");

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.Equal(403, response.Status);
    }

    [Fact]
    public async Task Hls_entry_is_forbidden_when_the_tenant_has_no_dvr_feature()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();
        await harness.DisableDvrFeatureAsync();

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.Equal(403, response.Status);
    }

    [Fact]
    public async Task Hls_entry_returns_503_when_the_stream_server_is_not_configured()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync(hlsConfigured: false);
        await harness.AddDvrAsync();

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.Equal(503, response.Status);
    }

    [Fact]
    public async Task Hls_entry_returns_a_signed_stream_url()
    {
        await using var harness = await MobileMediaHarnessCoverageS01.CreateAsync();
        await harness.AddDvrAsync();

        var response = await harness.GetAsync(PathFor(harness.CameraIdText), harness.CreatePrincipal());

        Assert.True(response.Status == 200, response.Body);
        Assert.Contains("\"name\":\"Lobby\"", response.Body, StringComparison.Ordinal);
        Assert.Contains("/api/v1/mobile/media/stream?token=", response.Body, StringComparison.Ordinal);
        Assert.Contains("resource=index.m3u8", response.Body, StringComparison.Ordinal);
    }
}
