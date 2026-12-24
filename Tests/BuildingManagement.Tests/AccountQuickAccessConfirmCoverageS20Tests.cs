using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the quick-login confirmation (POST) of AccountController:
/// token consumption, resident authentication failures, the forced PIN-change
/// challenge, tenant-boundary rejection and the successful cookie sign-in.
/// </summary>
public sealed class AccountQuickAccessConfirmCoverageS20Tests
{
    [Fact]
    public async Task QuickLoginConfirm_WithoutAToken_RedirectsToLoginChoice()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().QuickLoginConfirm("", harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("LoginChoice", redirect.ActionName);
    }

    [Fact]
    public async Task QuickLoginConfirm_WithAMalformedToken_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController();

        var result = await controller.QuickLoginConfirm("not-a-token", harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLoginConfirm_WhenResidentAuthenticationFails_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId, isPrimary: false);
        var controller = harness.CreateController();

        var result = await controller.QuickLoginConfirm(harness.CreateQuickToken(), harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLoginConfirm_WhenPinChangeIsRequired_StartsTheChallenge()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId, mustChangePin: true);
        await harness.SeedOccupancyAsync(resident.PersonId);
        var controller = harness.CreateController();

        var result = await controller.QuickLoginConfirm(harness.CreateQuickToken(), harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
        Assert.Equal(resident.AccountId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_account"));
    }

    [Fact]
    public async Task QuickLoginConfirm_WhenTenantAccessIsDenied_RedirectsToAccessDenied()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId);
        var controller = harness.CreateController();

        var result = await controller.QuickLoginConfirm(harness.CreateQuickToken(), harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("AccessDenied", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
    }

    [Fact]
    public async Task QuickLoginConfirm_WhenAuthorized_SignsInAndRedirectsHome()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId);
        await harness.SeedTenantMembershipAsync(tenantId, resident.AccountId);
        var controller = harness.CreateController();

        var result = await controller.QuickLoginConfirm(harness.CreateQuickToken(), harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<System.Security.Claims.ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()),
            Times.Once);
    }

    [Fact]
    public async Task QuickLoginConfirm_WhenTheThemeLookupFails_StillSignsIn()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId);
        await harness.SeedTenantMembershipAsync(tenantId, resident.AccountId);
        var controller = harness.CreateController(
            settings: harness.CreateSettingsService(new ThrowingDbContextFactoryCoverageS20()));

        var result = await controller.QuickLoginConfirm(harness.CreateQuickToken(), harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
    }

    private sealed class ThrowingDbContextFactoryCoverageS20 : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => throw new InvalidOperationException("theme lookup failed");

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("theme lookup failed");
    }
}
