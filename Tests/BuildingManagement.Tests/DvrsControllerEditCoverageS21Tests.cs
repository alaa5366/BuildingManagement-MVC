using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for the DVR edit command: endpoint validation, credential
/// rotation, and MediaMTX path reconciliation for active and deactivated devices.
/// </summary>
public sealed class DvrsControllerEditCoverageS21Tests : DvrsControllerCoverageS21TestBase
{
    [Fact]
    public async Task Edit_Post_WithAnInvalidEndpoint_RedirectsBackWithAnError()
    {
        var deviceId = await SeedDeviceAsync();
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "8.8.8.8", 554, "Hikvision", "admin", null, true);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DvrsController.Edit), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_WithANewPassword_RotatesTheCredential()
    {
        var deviceId = await SeedDeviceAsync(password: "old-pass");

        var result = await CreateController("admin").Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", "new-pass", true);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("new-pass", await Dvrs.GetDecryptedPasswordAsync(deviceId.ToString("N")));
    }

    [Fact]
    public async Task Edit_Post_ForAnActiveDevice_RegistersActiveCameraPaths()
    {
        var deviceId = await SeedDeviceAsync();
        var cameraId = await SeedCameraAsync(deviceId);
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, true);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
        Assert.Contains(Media.Calls, call =>
            call.StartsWith($"POST /v3/config/paths/replace/cam_{cameraId:N}", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Edit_Post_WhenARegistrationFails_ReportsTheError()
    {
        var deviceId = await SeedDeviceAsync();
        await SeedCameraAsync(deviceId);
        Media.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError)
        {
            Content = new StringContent("upstream-error")
        };
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, true);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Success"]);
    }

    [Fact]
    public async Task Edit_Post_WhenTheDeviceIsDeactivated_DeletesEveryCameraPath()
    {
        var deviceId = await SeedDeviceAsync();
        await SeedCameraAsync(deviceId, channel: 1);
        await SeedCameraAsync(deviceId, channel: 2);
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, isActive: false);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
        Assert.Equal(2, Media.Calls.Count(call =>
            call.StartsWith("POST /v3/config/paths/delete/", StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Edit_Post_WhenADeletionFails_ReportsTheError()
    {
        var deviceId = await SeedDeviceAsync();
        await SeedCameraAsync(deviceId);
        Media.Responder = _ => new HttpResponseMessage(System.Net.HttpStatusCode.InternalServerError);
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, isActive: false);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_WhenTheCredentialCannotBeRead_ReportsTheError()
    {
        var deviceId = await SeedDeviceAsync(withCredential: false);
        await SeedCameraAsync(deviceId);
        var controller = CreateController("admin");

        var result = await controller.Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, true);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Empty(Media.Calls);
    }
}
