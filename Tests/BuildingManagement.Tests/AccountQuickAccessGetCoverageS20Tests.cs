using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the quick-login preview (GET) of AccountController: missing,
/// malformed, wrong-purpose, unknown-apartment and already-used tokens show the
/// error page, while a resolvable resident shows the confirmation without consuming
/// the token.
/// </summary>
public sealed class AccountQuickAccessGetCoverageS20Tests
{
    [Fact]
    public async Task QuickLogin_WithoutAToken_RedirectsToLoginChoice()
    {
        var harness = new AccountControllerHarnessCoverageS20();

        var result = await harness.CreateController().QuickLogin("", harness.QrSecurity);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("LoginChoice", redirect.ActionName);
    }

    [Fact]
    public async Task QuickLogin_WithAMalformedToken_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var controller = harness.CreateController();

        var result = await controller.QuickLogin("not-a-token", harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
        Assert.Equal("no-store, no-cache, max-age=0", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", controller.Response.Headers.Pragma.ToString());
        Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task QuickLogin_WithANonLoginPurpose_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var token = harness.CreateQuickToken(purpose: "pin");
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLogin_WithAnUnknownApartment_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var token = harness.CreateQuickToken(buildingId: "missing-building");
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLogin_WithNoResidentAccounts_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var token = harness.CreateQuickToken();
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLogin_WithAResident_ShowsTheConfirmation()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId);
        var token = harness.CreateQuickToken();
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginConfirm", view.ViewName);
        Assert.Equal(token, (string)controller.ViewBag.Token);
        Assert.Equal(101, (int)controller.ViewBag.AptNumber);
        Assert.Equal("Tower", (string)controller.ViewBag.BuildingName);
    }

    [Fact]
    public async Task QuickLogin_ForAUsedOneTimeToken_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var token = harness.CreateQuickToken();
        var validation = await harness.QrSecurity.ValidateQuickToken(token);
        Assert.True(await harness.QrSecurity.TryConsumeQuickTokenAsync(validation.Data!));
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task QuickLogin_ForRecoveryWithoutAPrimaryOccupant_ShowsTheError()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId, isPrimary: false);
        var token = harness.CreateQuickToken(purpose: "recovery");
        await harness.QrSecurity.RegisterRecoveryTokenAsync(
            token, AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        var controller = harness.CreateController();

        var result = await controller.QuickLogin(token, harness.QrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }
}
