using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for camera-level DVR commands: adding a camera through MediaMTX
/// registration, rollback when registration fails, and the deletion paths.
/// </summary>
public sealed class DvrsControllerCameraCoverageS21Tests : DvrsControllerCoverageS21TestBase
{
    [Fact]
    public async Task AddCamera_ForAnotherBuilding_Forbids()
    {
        var deviceId = await SeedDeviceAsync();

        var result = await CreateController("admin", "other-building")
            .AddCamera(deviceId.ToString("N"), "Lobby", 1, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task AddCamera_WithAnUnsafeRtspPath_RedirectsWithAnError()
    {
        var deviceId = await SeedDeviceAsync();
        var controller = CreateController("admin");

        var result = await controller.AddCamera(deviceId.ToString("N"), "Lobby", 1, "http://evil.test/stream");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DvrsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddCamera_WithAValidChannel_RegistersThePathAndKeepsTheCamera()
    {
        var deviceId = await SeedDeviceAsync();
        var controller = CreateController("admin");

        var result = await controller.AddCamera(deviceId.ToString("N"), "Lobby", 1, "Streaming/Channels/101");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(Options);
        Assert.True((await db.MediaDeviceChannels.SingleAsync()).IsActive);
        Assert.Contains(Media.Calls, call =>
            call.StartsWith("POST /v3/config/paths/replace/cam_", StringComparison.Ordinal));
    }

    [Fact]
    public async Task AddCamera_WhenRegistrationFails_DeactivatesTheCameraAndReportsTheError()
    {
        var deviceId = await SeedDeviceAsync();
        Media.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("upstream-error")
        };
        var controller = CreateController("admin");

        var result = await controller.AddCamera(deviceId.ToString("N"), "Lobby", 1, "");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        await using var db = new AppDbContext(Options);
        Assert.False((await db.MediaDeviceChannels.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DeleteCamera_WhenTheMediaPathIsDeleted_DeactivatesTheCamera()
    {
        var deviceId = await SeedDeviceAsync();
        var cameraId = await SeedCameraAsync(deviceId);
        var controller = CreateController("admin");

        var result = await controller.DeleteCamera(cameraId.ToString("N"), deviceId.ToString("N"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(Options);
        Assert.False((await db.MediaDeviceChannels.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DeleteCamera_WhenTheMediaPathCannotBeDeleted_KeepsTheCamera()
    {
        var deviceId = await SeedDeviceAsync();
        var cameraId = await SeedCameraAsync(deviceId);
        Media.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
        var controller = CreateController("admin");

        var result = await controller.DeleteCamera(cameraId.ToString("N"), deviceId.ToString("N"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        await using var db = new AppDbContext(Options);
        Assert.True((await db.MediaDeviceChannels.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task Delete_RemovesTheDeviceAndItsMediaPaths()
    {
        var deviceId = await SeedDeviceAsync();
        await SeedCameraAsync(deviceId);
        var controller = CreateController("admin");

        var result = await controller.Delete(deviceId.ToString("N"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DvrsController.Index), redirect.ActionName);
        Assert.Equal(BuildingId, redirect.RouteValues!["buildingId"]?.ToString());
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(Options);
        Assert.False((await db.MediaDevices.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task Delete_WhenAMediaPathCannotBeDeleted_KeepsTheDevice()
    {
        var deviceId = await SeedDeviceAsync();
        await SeedCameraAsync(deviceId);
        Media.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
        var controller = CreateController("admin");

        var result = await controller.Delete(deviceId.ToString("N"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        await using var db = new AppDbContext(Options);
        Assert.True((await db.MediaDevices.SingleAsync()).IsActive);
    }
}
