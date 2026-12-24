using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for the DVR management read actions: building scoping on
/// <c>Index</c>, and the details/edit forms when the building row is missing.
/// </summary>
public sealed class DvrsControllerQueryCoverageS21Tests : DvrsControllerCoverageS21TestBase
{
    [Fact]
    public async Task Index_AsAdminForAnotherBuilding_IgnoresTheParameterAndUsesTheClaim()
    {
        await SeedBuildingAsync();
        await SeedBuildingAsync("other-building");

        var result = await CreateController("admin").Index("other-building");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(BuildingId, view.ViewData["BuildingId"]);
    }

    [Fact]
    public async Task Index_AsAdminWithoutABuildingClaim_ReturnsNotFound()
    {
        var result = await CreateController("admin", buildingId: null).Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_AsSuperAdminForAMissingBuilding_ReturnsNotFound()
    {
        var result = await CreateController("superadmin").Index("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Details_WhenTheBuildingRowIsMissing_ReturnsTheDvrWithoutBuildingMetadata()
    {
        var deviceId = await SeedDeviceAsync(buildingId: "ghost", withBuilding: false);

        var result = await CreateController("admin", "ghost").Details(deviceId.ToString("N"));

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewData["BuildingName"]);
        Assert.Null(view.ViewData["BuildingNumber"]);
    }

    [Fact]
    public async Task Edit_Get_WhenTheBuildingRowIsMissing_ReturnsTheDvrWithoutBuildingMetadata()
    {
        var deviceId = await SeedDeviceAsync(buildingId: "ghost", withBuilding: false);

        var result = await CreateController("admin", "ghost").Edit(deviceId.ToString("N"));

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewData["BuildingName"]);
    }

    [Fact]
    public async Task Create_Post_WithInvalidModelState_ReturnsTheFormWithBuildingMetadata()
    {
        await SeedBuildingAsync();
        var controller = CreateController("admin");
        controller.ModelState.AddModelError("name", "required");

        var result = await controller.Create(
            BuildingId, "", "192.168.1.50", 554, "Hikvision", "admin", "pass");

        var view = Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Equal("Tower", view.ViewData["BuildingName"]);
        Assert.Equal(BuildingId, view.ViewData["BuildingId"]);
    }

    [Fact]
    public async Task Create_Post_WithValidInput_CreatesTheDeviceAndRedirectsToDetails()
    {
        await SeedBuildingAsync();
        var controller = CreateController("admin");

        var result = await controller.Create(
            BuildingId, "Front DVR", "192.168.1.60", 554, "Hikvision", "admin", "pass");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DvrsController.Details), redirect.ActionName);
        Assert.NotNull(redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(Options);
        Assert.Equal("Front DVR", (await db.MediaDevices.SingleAsync()).Name);
    }

    [Fact]
    public async Task Edit_Post_ForAMissingDvr_ReturnsNotFound()
    {
        var result = await CreateController("admin").Edit(
            Guid.NewGuid().ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, true);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Post_ForAnotherBuilding_Forbids()
    {
        var deviceId = await SeedDeviceAsync();

        var result = await CreateController("admin", "other-building").Edit(
            deviceId.ToString("N"), "DVR", "192.168.1.50", 554, "Hikvision", "admin", null, true);

        Assert.IsType<ForbidResult>(result);
    }
}
