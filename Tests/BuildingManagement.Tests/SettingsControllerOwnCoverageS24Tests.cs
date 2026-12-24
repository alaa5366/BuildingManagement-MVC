using System.Globalization;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the personal settings screen of <see cref="SettingsController"/>: the own-settings
/// projection, two-factor capability flags, validation, PIN rules and preference persistence.
/// </summary>
public sealed class SettingsControllerOwnCoverageS24Tests
{
    [Fact]
    public async Task Own_Get_ForAResident_ReturnsTheOwnSettings()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();

        var result = await support.CreateController("resident", accountId).Own();

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<OwnSettings>(view.Model);
        Assert.Equal(true, view.ViewData["IsResident"]);
    }

    [Fact]
    public async Task Own_Get_ForAnAdmin_ComputesBothTwoFactorCapabilities()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        await support.SeedRoleAsync(accountId, "admin", scopeType: 1, buildingId: "b1");

        var result = await support.CreateController("admin", accountId, "b1").Own();

        var view = Assert.IsType<ViewResult>(result);
        Assert.True(Assert.IsType<bool>(view.ViewData["CanManageTwoFactor"]));
        Assert.True(Assert.IsType<bool>(view.ViewData["CanDisableTwoFactor"]));
    }

    [Fact]
    public async Task Own_Get_ForAnImpersonatedAdmin_DisablesTwoFactorManagement()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        await support.SeedRoleAsync(accountId, "admin", scopeType: 1, buildingId: "b1");

        var result = await support.CreateController("admin", accountId, "b1", impersonated: true).Own();

        var view = Assert.IsType<ViewResult>(result);
        Assert.False(Assert.IsType<bool>(view.ViewData["CanManageTwoFactor"]));
        Assert.False(Assert.IsType<bool>(view.ViewData["CanDisableTwoFactor"]));
    }

    [Fact]
    public async Task Own_Get_WhenLoadingThrows_ReturnsAnEmptySettingsViewWithAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("resident", accountId);
        support.Factory.ThrowOnCreate = true;

        var result = await controller.Own();

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<OwnSettings>(view.Model);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Own_Post_WithAnInvalidModelState_RedirectsWithAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("resident", accountId);
        controller.ModelState.AddModelError("DisplayName", "required");

        var result = await controller.Own(new OwnSettings());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Own), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Own_Post_WithANonNumericCurrentPin_RedirectsWithAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();

        var result = await support.CreateController("resident", accountId).Own(new OwnSettings
        {
            DisplayName = "Resident",
            NewPin = "123456",
            ConfirmNewPin = "123456",
            CurrentPin = "12ab56"
        });

        Assert.IsType<RedirectToActionResult>(result);
    }

    [Theory]
    [InlineData("dark", "dark")]
    [InlineData(" OCEAN ", "ocean")]
    [InlineData("neon", "green")]
    public async Task Own_Post_WhenEverythingSaves_RedirectsToOwnAndStoresTheTheme(string theme, string cookieValue)
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        await support.SeedRoleAsync(accountId, "superadmin");
        await support.SeedLanguageAsync("en");
        var controller = support.CreateController("superadmin", accountId);
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        try
        {
            var result = await controller.Own(new OwnSettings
            {
                DisplayName = "Settings User",
                Language = "en",
                UiTheme = theme,
                PreferredPaymentMethod = "cash"
            });

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal(nameof(SettingsController.Own), redirect.ActionName);
            Assert.NotNull(controller.TempData["Message"]);
            Assert.Contains($"bm_theme={cookieValue}", controller.Response.Headers.SetCookie.ToString());
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Own_Post_WhenTheLanguageChanges_RedirectsToTheLanguageSetter()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        await support.SeedRoleAsync(accountId, "superadmin");
        await support.SeedLanguageAsync("en");
        await support.SeedLanguageAsync("fr");
        var controller = support.CreateController("superadmin", accountId);
        var url = new Moq.Mock<IUrlHelper>();
        url.Setup(helper => helper.Action(Moq.It.IsAny<UrlActionContext>())).Returns("/Settings/Own");
        controller.Url = url.Object;
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        try
        {
            var result = await controller.Own(new OwnSettings
            {
                DisplayName = "Settings User",
                Language = "fr",
                PreferredPaymentMethod = "cash"
            });

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Language", redirect.ControllerName);
            Assert.Equal("Set", redirect.ActionName);
            Assert.Equal("fr", redirect.RouteValues!["lang"]);
            Assert.Equal("/Settings/Own", redirect.RouteValues["returnUrl"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Own_Post_WhenOnlyPreferencesSave_ShowsAPartialSuccessMessage()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        await support.SeedLanguageAsync("en");
        var controller = support.CreateController("tenantbilling", accountId);
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("en");
        try
        {
            var result = await controller.Own(new OwnSettings
            {
                DisplayName = "Settings User",
                Language = "en",
                PreferredPaymentMethod = "cash"
            });

            Assert.IsType<RedirectToActionResult>(result);
            Assert.NotNull(controller.TempData["Message"]);
            Assert.Null(controller.TempData["Error"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }

    [Fact]
    public async Task Own_Post_WhenBothSavesFail_ShowsAnError()
    {
        var support = new SettingsSupportCoverageS24();
        var accountId = await support.SeedAccountAsync();
        var controller = support.CreateController("tenantbilling", accountId);
        var original = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo("fr");
        try
        {
            var result = await controller.Own(new OwnSettings
            {
                DisplayName = "Settings User",
                Language = "fr",
                PreferredPaymentMethod = "cash"
            });

            Assert.IsType<RedirectToActionResult>(result);
            Assert.NotNull(controller.TempData["Error"]);
            Assert.Null(controller.TempData["Message"]);
        }
        finally
        {
            CultureInfo.CurrentUICulture = original;
        }
    }
}
