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
/// Raises coverage of the two-factor enrollment POST of AccountController: a pending
/// mandatory enrollment is discarded by the current MFA policy, anonymous callers are
/// challenged, and optional enrollment refreshes the cookie or re-renders the setup.
/// </summary>
public sealed class AccountMfaEnrollmentCoverageS20Tests
{
    [Fact]
    public async Task EnableTwoFactor_ForMandatoryEnrollment_RedirectsToTheLogin()
    {
        // The current AdministratorMfaPolicy mandates enrollment for no role, so a
        // pending enrollment cannot be completed: it is cleared and the user logs in again.
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync(
            "admin", AccountControllerHarnessCoverageS20.BuildingId);
        var controller = harness.CreateController();
        var secret = TwoFactorService.CreateSecret();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult
            {
                Success = true,
                Uid = account.AccountId.ToString("D"),
                Role = "admin",
                UsesTargetIdentity = true,
                SecurityStamp = account.SecurityStamp,
                BuildingIds = new List<string> { AccountControllerHarnessCoverageS20.BuildingId }
            },
            requiresEnrollment: true));
        controller.HttpContext.Session.SetString("2fa_setup_secret", secret);
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm
        {
            Code = TotpAuthenticator.GenerateCode(secret, DateTimeOffset.UtcNow)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task EnableTwoFactor_ForAnonymousUser_Challenges()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().EnableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task EnableTwoFactor_ForAnAdmin_EnablesMfaAndRefreshesTheCookie()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin", email: "admin@example.test");
        var controller = harness.CreateController(AccountControllerHarnessCoverageS20.Principal(
            "admin", account.AccountId, "admin@example.test"));
        var secret = TwoFactorService.CreateSecret();
        controller.HttpContext.Session.SetString("2fa_setup_secret", secret);
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm
        {
            Code = TotpAuthenticator.GenerateCode(secret, DateTimeOffset.UtcNow)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.TwoFactorRecoveryCodes), redirect.ActionName);
        Assert.NotNull(controller.TempData["TwoFactorRecoveryCodes"]);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<System.Security.Claims.ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()),
            Times.Once);
    }

    [Fact]
    public async Task EnableTwoFactor_ForAnAdminWithAnInvalidCode_RendersTheSetup()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin", email: "admin@example.test");
        var controller = harness.CreateController(AccountControllerHarnessCoverageS20.Principal(
            "admin", account.AccountId, "admin@example.test"));
        controller.HttpContext.Session.SetString("2fa_setup_secret", TwoFactorService.CreateSecret());
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm { Code = "000000" });

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("TwoFactorSetup", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
        Assert.StartsWith("data:image/png;base64,", (string)controller.ViewBag.QrDataUri);
    }
}
