using System.Security.Claims;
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
/// Raises coverage of the second-factor challenge completion in AccountController:
/// a valid code signs the pending principal in, a stale role context or missing tenant
/// membership is rejected, a locked throttle renders the login with an error, and a
/// pending enrollment is forwarded to the setup page.
/// </summary>
public sealed class AccountMfaChallengeCoverageS20Tests
{
    [Fact]
    public async Task VerifyTwoFactor_WithAValidCode_SignsInAndRedirectsByRole()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        var secret = await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult
            {
                Success = true,
                Uid = account.AccountId.ToString("D"),
                Role = "admin",
                Email = "admin@example.test"
            },
            throttleKey: "acct:admin@example.test"));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm
        {
            Code = AccountControllerHarnessCoverageS20.NextStepCode(secret)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()),
            Times.Once);
    }

    [Fact]
    public async Task VerifyTwoFactor_WithAStaleRoleContext_RedirectsToTheLogin()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var account = await harness.SeedAccountAsync("admin");
        var secret = await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult
            {
                Success = true,
                Uid = account.AccountId.ToString("D"),
                Role = "admin",
                UsesTargetIdentity = true,
                SecurityStamp = "stale-stamp"
            }));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm
        {
            Code = AccountControllerHarnessCoverageS20.NextStepCode(secret)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task VerifyTwoFactor_WhenTenantAccessIsDenied_RedirectsToAccessDenied()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var account = await harness.SeedAccountAsync(
            "admin", AccountControllerHarnessCoverageS20.BuildingId);
        var secret = await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult
            {
                Success = true,
                Uid = account.AccountId.ToString("D"),
                Role = "admin",
                UsesTargetIdentity = true,
                SecurityStamp = account.SecurityStamp,
                BuildingIds = new List<string> { AccountControllerHarnessCoverageS20.BuildingId }
            }));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm
        {
            Code = AccountControllerHarnessCoverageS20.NextStepCode(secret)
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("AccessDenied", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
    }

    [Fact]
    public async Task VerifyTwoFactor_WhenTheAccountIsLocked_ShowsTheLockMessage()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController();
        for (var attempt = 0; attempt < 5; attempt++)
            harness.Throttle.RegisterFailure("acct:locked", null);
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult { Success = true, Uid = Guid.NewGuid().ToString("D"), Role = "admin" },
            throttleKey: "acct:locked"));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("UnifiedLogin", view.ViewName);
        Assert.True((bool)controller.ViewBag.TwoFactorStep);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task VerifyTwoFactor_WhenEnrollmentIsPending_RedirectsToTheSetup()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult { Success = true, Uid = Guid.NewGuid().ToString("D"), Role = "admin" },
            requiresEnrollment: true));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.TwoFactorSetup), redirect.ActionName);
    }
}
