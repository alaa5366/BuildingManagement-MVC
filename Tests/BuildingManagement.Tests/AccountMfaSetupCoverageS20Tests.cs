using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the enrollment view of AccountController: a pending mandatory
/// enrollment is cleared and redirected because the current administrator MFA policy
/// mandates enrollment for no role, and a non-administrator is forbidden.
/// </summary>
public sealed class AccountMfaSetupCoverageS20Tests
{
    [Fact]
    public async Task TwoFactorSetup_ForMandatoryEnrollment_ClearsAndRedirects()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync(
            "admin", AccountControllerHarnessCoverageS20.BuildingId);
        var controller = harness.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", AccountControllerHarnessCoverageS20.PendingJson(
            new AuthResult
            {
                Success = true,
                Uid = account.AccountId.ToString("D"),
                Role = "admin",
                UsesTargetIdentity = true,
                SecurityStamp = account.SecurityStamp,
                BuildingIds = new List<string> { AccountControllerHarnessCoverageS20.BuildingId },
                Email = "admin@example.test"
            },
            requiresEnrollment: true));
        controller.HttpContext.Session.SetString("2fa_setup_secret", TwoFactorService.CreateSecret());
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.TwoFactorSetup();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task TwoFactorSetup_ForAnUnauthorizedRole_Forbids()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController(
            AccountControllerHarnessCoverageS20.Principal("resident", Guid.NewGuid()));

        var result = await controller.TwoFactorSetup();

        Assert.IsType<ForbidResult>(result);
    }
}
