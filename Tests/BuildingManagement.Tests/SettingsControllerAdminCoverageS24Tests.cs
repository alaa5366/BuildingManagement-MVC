using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the admin-facing parts of <see cref="SettingsController"/>: role routing and the
/// successful and failing global/building settings writes.
/// </summary>
public sealed class SettingsControllerAdminCoverageS24Tests
{
    [Theory]
    [InlineData("superadmin", nameof(SettingsController.Global))]
    [InlineData("admin", nameof(SettingsController.Building))]
    [InlineData("resident", nameof(SettingsController.Own))]
    public void Index_RoutesByRole(string role, string expectedAction)
    {
        var support = new SettingsSupportCoverageS24();

        var result = support.CreateController(role, Guid.NewGuid()).Index();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(expectedAction, redirect.ActionName);
    }

    [Fact]
    public async Task Global_Post_WhenSavingSucceeds_RedirectsWithAMessage()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("superadmin", accountId);

        var result = await controller.Global(new GlobalSettings { AppName = "S24 App" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Global), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task Global_Post_WhenTheDatabaseFails_RedirectsWithAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("superadmin", accountId);
        support.Factory.ThrowOnCreate = true;

        var result = await controller.Global(new GlobalSettings());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Global), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Building_Post_WhenTheDatabaseFails_RedirectsToTheBuildingWithAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("superadmin", accountId);
        support.Factory.ThrowOnCreate = true;

        var result = await controller.Building("b1", new BuildingSettings());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Building), redirect.ActionName);
        Assert.Equal("b1", redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Error"]);
    }
}
