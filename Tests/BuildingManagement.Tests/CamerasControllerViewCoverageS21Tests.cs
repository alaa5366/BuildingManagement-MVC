using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for the camera wall and HLS URL endpoint: role scoping,
/// inactive devices, and HLS base URL configuration validation.
/// </summary>
public sealed class CamerasControllerViewCoverageS21Tests : CamerasControllerCoverageS21TestBase
{
    [Fact]
    public async Task Live_AsSuperAdminWithABuilding_ReturnsTheCameraWall()
    {
        await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("superadmin", buildingId: null).Live(BuildingId);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Single(Assert.IsType<List<CameraEntity>>(view.Model));
    }

    [Fact]
    public async Task Live_ForAResidentOfTheBuilding_OrdersActiveCamerasByName()
    {
        await SeedDeviceAsync(channels: new[] { (1, "Zeta", true), (2, "Alpha", true), (3, "Hidden", false) });

        var result = await CreateController("resident").Live(BuildingId);

        var view = Assert.IsType<ViewResult>(result);
        var cameras = Assert.IsType<List<CameraEntity>>(view.Model);
        Assert.Equal(new[] { "Alpha", "Zeta" }, cameras.Select(camera => camera.Name));
        Assert.Equal(BuildingId, view.ViewData["BuildingId"]);
    }

    [Fact]
    public async Task Live_ForAResidentOfAnotherBuilding_IsForbidden()
    {
        var result = await CreateController("resident", "other-building").Live(BuildingId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Live_ForACallerWithoutAnAllowedRole_IsForbidden()
    {
        var result = await CreateController("user").Live(BuildingId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_ForAnInactiveCamera_ReturnsNotFound()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", false) });

        var result = await CreateController("admin").GetHlsUrl(cameraId);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_ForAnInactiveDvr_ReturnsNotFound()
    {
        var cameraId = await SeedDeviceAsync(deviceActive: false, channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin").GetHlsUrl(cameraId);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_ForAResidentOfTheBuilding_ReturnsTheStreamUrl()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("resident").GetHlsUrl(cameraId);

        Assert.IsType<JsonResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_ForACallerWithoutAnAllowedRole_IsForbidden()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("user").GetHlsUrl(cameraId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_WhenTheStreamRouteCannotBeBuilt_Returns503()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", urlAction: _ => null).GetHlsUrl(cameraId);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status.StatusCode);
    }

    [Fact]
    public async Task GetHlsUrl_WithAWhitespaceBaseUrlInDevelopment_FallsBackToLocalhost()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", hlsBaseUrl: "   ").GetHlsUrl(cameraId);

        Assert.IsType<JsonResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_WithATrailingSlash_ReturnsTheStreamUrl()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", hlsBaseUrl: "http://hls.test/").GetHlsUrl(cameraId);

        Assert.IsType<JsonResult>(result);
    }
}
