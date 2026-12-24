using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the two-factor settings actions of AccountController: setup
/// start guards and session bootstrap, plus every disable outcome (missing code,
/// wrong code, successful disable with sign-out, and impersonation).
/// </summary>
public sealed class AccountMfaSettingsCoverageS20Tests
{
    [Fact]
    public async Task BeginTwoFactorSetup_ForAnonymousUser_Challenges()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().BeginTwoFactorSetup();

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task BeginTwoFactorSetup_ForResident_Forbids()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("resident", Guid.NewGuid()));

        var result = await controller.BeginTwoFactorSetup();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task BeginTwoFactorSetup_WhenAlreadyEnabled_RedirectsToSettings()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", account.AccountId));

        var result = await controller.BeginTwoFactorSetup();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.Equal("Settings", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task BeginTwoFactorSetup_WhenNotEnabled_StartsTheSetupSession()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", account.AccountId));

        var result = await controller.BeginTwoFactorSetup();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.TwoFactorSetup), redirect.ActionName);
        Assert.False(string.IsNullOrWhiteSpace(controller.HttpContext.Session.GetString("2fa_setup_secret")));
        Assert.False(string.IsNullOrWhiteSpace(controller.HttpContext.Session.GetString("2fa_setup_expires")));
    }

    [Fact]
    public async Task TwoFactorSettings_ForAnAuthorizedAdmin_RedirectsToSettings()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", Guid.NewGuid()));

        var result = controller.TwoFactorSettings();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.Equal("Settings", redirect.ControllerName);
    }

    [Fact]
    public async Task DisableTwoFactor_WithoutAnAccountIdentifier_Forbids()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController(AccountControllerHarnessCoverageS20.Principal("admin"));

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DisableTwoFactor_ForImpersonatedAdmin_Forbids()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController(AccountControllerHarnessCoverageS20.Principal(
            "admin", Guid.NewGuid(), impersonated: true));

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DisableTwoFactor_WithoutACode_RedirectsWithAnError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", account.AccountId));

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task DisableTwoFactor_WithAnInvalidCode_RedirectsWithAnError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", account.AccountId));

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "000000" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task DisableTwoFactor_WithAValidCode_SignsOutAndRedirectsToTheLogin()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        var secret = await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("admin", account.AccountId));

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm
        {
            Code = AccountControllerHarnessCoverageS20.NextStepCode(secret)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        harness.Authentication.Verify(
            a => a.SignOutAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<AuthenticationProperties?>()),
            Times.Once);
    }
}
