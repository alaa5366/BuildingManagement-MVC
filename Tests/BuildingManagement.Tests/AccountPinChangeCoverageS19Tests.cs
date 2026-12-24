using System.Globalization;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the PIN change flow of Controllers/AccountController.Pin.cs: challenge
/// validation, PIN format guards, and the post-change continuation per role
/// (resident, admin, tenant billing and multi-context accounts).
/// </summary>
public sealed class AccountPinChangeCoverageS19Tests
{
    private readonly AccountControllerFixtureCoverageS19 _fixture = new();

    private static void SetChallenge(
        AccountController controller, SeededAccountCoverageS19 account, string role,
        string? buildingId = null, string? apartmentId = null)
    {
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", account.AccountId.ToString("D"));
        session.SetString("resident_pin_change_stamp", "stamp-" + account.AccountId.ToString("N"));
        session.SetString("resident_pin_change_identifier", account.Phone);
        session.SetString("resident_pin_change_role", role);
        if (buildingId != null) session.SetString("resident_pin_change_building", buildingId);
        if (apartmentId != null) session.SetString("resident_pin_change_apartment", apartmentId);
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ChangePin_Get_WithAnIncompleteChallenge_RedirectsToLogin()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("resident_pin_change_account", Guid.NewGuid().ToString("D"));
        controller.HttpContext.Session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString(CultureInfo.InvariantCulture));

        var result = controller.ChangePin();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task ChangePin_Post_WithoutAChallenge_RedirectsToLogin()
    {
        var result = await _fixture.CreateController().ChangePin(new ResidentPinChangeVm
        {
            NewPin = "123456", ConfirmNewPin = "123456"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task ChangePin_Post_WithAShortPin_ShowsTheFormatError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        var controller = _fixture.CreateController();
        SetChallenge(controller, resident, "resident");

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "12345", ConfirmNewPin = "12345"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task ChangePin_Post_WithANonDigitPin_ShowsTheFormatError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        var controller = _fixture.CreateController();
        SetChallenge(controller, resident, "resident");

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "12345a", ConfirmNewPin = "12345a"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task ChangePin_Post_WithANonGuidChallengeAccount_RedirectsToLogin()
    {
        var controller = _fixture.CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", "not-a-guid");
        session.SetString("resident_pin_change_stamp", "stamp");
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString(CultureInfo.InvariantCulture));

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "123456", ConfirmNewPin = "123456"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(session.GetString("resident_pin_change_account"));
    }

    [Fact]
    public async Task ChangePin_Post_WithAValidResident_SignsInToResidentHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var resident = await _fixture.SeedResidentAsync(
            seeded.BuildingId, seeded.ApartmentId, mustChangePin: true);
        await _fixture.AddTenantMembershipAsync(tenantId, resident.AccountId);
        var authentication = new CapturingAuthenticationServiceCoverageS19();
        var controller = _fixture.CreateController(authentication: authentication);
        SetChallenge(controller, resident, "resident", seeded.BuildingId, seeded.ApartmentId);

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "888888", ConfirmNewPin = "888888"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
        Assert.NotNull(authentication.SignedInPrincipal);
    }

    [Fact]
    public async Task ChangePin_Post_WithMultiRoleAndNoContexts_RedirectsWithError()
    {
        var account = await _fixture.SeedAccountAsync("01000000010", "101010", "Bare", mustChangePin: true);
        var controller = _fixture.CreateController();
        SetChallenge(controller, account, "multi");

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "202020", ConfirmNewPin = "202020"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ChangePin_Post_WithMultiRoleAndSeveralContexts_RedirectsToSelection()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var account = await _fixture.SeedAccountAsync("01000000011", "111222", "Dual", mustChangePin: true);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "resident", 2,
            seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddOccupancyAsync(account.PersonId, seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "admin", 1, seeded.BuildingId);
        var controller = _fixture.CreateController();
        SetChallenge(controller, account, "multi");

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "333444", ConfirmNewPin = "333444"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.SelectRoleContext), redirect.ActionName);
    }

    [Fact]
    public async Task ChangePin_Post_WithMultiRoleAndOneContext_SignsIn()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var resident = await _fixture.SeedResidentAsync(
            seeded.BuildingId, seeded.ApartmentId, mustChangePin: true);
        await _fixture.AddTenantMembershipAsync(tenantId, resident.AccountId, TenantMembershipRole.Viewer);
        var controller = _fixture.CreateController();
        SetChallenge(controller, resident, "multi");

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "555666", ConfirmNewPin = "555666"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("ResidentHome", redirect.ControllerName);
    }

    [Fact]
    public async Task ChangePin_Post_WithAdminRoleAndNoAdminAccount_RedirectsWithError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(
            seeded.BuildingId, seeded.ApartmentId, mustChangePin: true);
        var controller = _fixture.CreateController();
        SetChallenge(controller, resident, "admin", seeded.BuildingId);

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "777888", ConfirmNewPin = "777888"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task ChangePin_Post_WithAdminRole_SignsInToAdminHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var admin = await _fixture.SeedAdminAsync(seeded.BuildingId, mustChangePin: true);
        await _fixture.AddTenantMembershipAsync(tenantId, admin.AccountId);
        var controller = _fixture.CreateController();
        SetChallenge(controller, admin, "admin", seeded.BuildingId);

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "999000", ConfirmNewPin = "999000"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
    }

    [Fact]
    public async Task ChangePin_Post_WithTenantBillingRole_SignsInToTenantBilling()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var billing = await _fixture.SeedTenantBillingAsync(tenantId, mustChangePin: true);
        var controller = _fixture.CreateController();
        SetChallenge(controller, billing, "tenantbilling");
        controller.HttpContext.Session.SetString("resident_pin_change_tenant", tenantId.ToString("D"));

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "121314", ConfirmNewPin = "121314"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("TenantBilling", redirect.ControllerName);
    }
}
