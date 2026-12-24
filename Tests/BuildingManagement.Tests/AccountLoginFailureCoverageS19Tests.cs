using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the guard branches of the AccountController sign-in entry points in
/// Controllers/AccountController.Login.cs: invalid form state, throttled accounts,
/// unresolvable apartments and incomplete second-factor session state.
/// </summary>
[Collection("SuperAdmin configuration")]
public sealed class AccountLoginFailureCoverageS19Tests
{
    private readonly AccountControllerFixtureCoverageS19 _fixture = new();

    private static string PendingSignInJson(bool requiresEnrollment) =>
        JsonSerializer.Serialize(new
        {
            Result = new AuthResult { Uid = Guid.NewGuid().ToString("D"), Role = "admin" },
            ThrottleKey = "acct:+201000000001",
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5),
            RequiresEnrollment = requiresEnrollment
        });

    [Fact]
    public async Task LoginResident_Post_WithInvalidModelState_ReturnsTheForm()
    {
        var controller = _fixture.CreateController();
        controller.ModelState.AddModelError(nameof(ResidentLoginVm.Phone), "required");

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = "building-1", FloorId = "floor-1", AptId = "apt-1",
            Phone = "01000000001", Pin = "111111"
        });

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task LoginResident_Post_WhenThrottled_ShowsTheLockedMessage()
    {
        var throttle = new LoginThrottle(_fixture.Cache);
        AccountControllerFixtureCoverageS19.LockAccountCoverageS19(throttle, "01000000001");
        var controller = _fixture.CreateController(throttle);

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = "building-1", FloorId = "floor-1", AptId = "apt-1",
            Phone = "01000000001", Pin = "111111"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginResident_Post_WithAnUnknownFloor_ShowsTheError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var controller = _fixture.CreateController();

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = seeded.BuildingId, FloorId = "missing-floor", AptId = seeded.ApartmentId,
            Phone = "01000000001", Pin = "111111"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginResident_Post_WithAWrongPin_ShowsTheError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        var controller = _fixture.CreateController();

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = seeded.BuildingId, FloorId = seeded.FloorId, AptId = seeded.ApartmentId,
            Phone = resident.Phone, Pin = "999999"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginAdmin_Post_WithInvalidModelState_ReturnsTheForm()
    {
        var controller = _fixture.CreateController();
        controller.ModelState.AddModelError(nameof(AdminLoginVm.Phone), "required");

        var result = await controller.LoginAdmin(new AdminLoginVm
        {
            BuildingId = "building-1", Phone = "01000000002", Pin = "222222"
        });

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task LoginAdmin_Post_WhenThrottled_ShowsTheLockedMessage()
    {
        var throttle = new LoginThrottle(_fixture.Cache);
        AccountControllerFixtureCoverageS19.LockAccountCoverageS19(throttle, "01000000002");
        var controller = _fixture.CreateController(throttle);

        var result = await controller.LoginAdmin(new AdminLoginVm
        {
            BuildingId = "building-1", Phone = "01000000002", Pin = "222222"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginAdmin_Post_WithAnUnknownPhone_ShowsTheError()
    {
        var controller = _fixture.CreateController();

        var result = await controller.LoginAdmin(new AdminLoginVm
        {
            BuildingId = "building-1", Phone = "01000000002", Pin = "222222"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginSuperAdmin_Post_WithInvalidModelState_ReturnsTheForm()
    {
        var controller = _fixture.CreateController();
        controller.ModelState.AddModelError(nameof(SuperAdminLoginVm.Email), "required");

        var result = await controller.LoginSuperAdmin(new SuperAdminLoginVm
        {
            Email = "root@example.test", Password = "secret"
        });

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task LoginSuperAdmin_Post_WhenThrottled_ShowsTheLockedMessage()
    {
        var throttle = new LoginThrottle(_fixture.Cache);
        AccountControllerFixtureCoverageS19.LockAccountCoverageS19(throttle, "root@example.test");
        var controller = _fixture.CreateController(throttle);

        var result = await controller.LoginSuperAdmin(new SuperAdminLoginVm
        {
            Email = "root@example.test", Password = "secret"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public void UnifiedLogin_Get_WithAPendingEnrollment_RedirectsToSetup()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", PendingSignInJson(requiresEnrollment: true));

        var result = controller.UnifiedLogin("return-url");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.TwoFactorSetup), redirect.ActionName);
    }

    [Fact]
    public void UnifiedLogin_Get_WithAPendingChallenge_ShowsTheCodeStep()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", PendingSignInJson(requiresEnrollment: false));

        var result = controller.UnifiedLogin((string?)null);

        Assert.IsType<ViewResult>(result);
        Assert.Equal(true, controller.ViewBag.TwoFactorStep);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithInvalidModelState_ReturnsTheForm()
    {
        var controller = _fixture.CreateController();
        controller.ModelState.AddModelError(nameof(UnifiedLoginVm.Identifier), "required");

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = "01000000001", Credential = "111111"
        });

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WhenThrottled_ShowsTheLockedMessage()
    {
        var throttle = new LoginThrottle(_fixture.Cache);
        AccountControllerFixtureCoverageS19.LockAccountCoverageS19(throttle, "01000000001");
        var controller = _fixture.CreateController(throttle);

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = "01000000001", Credential = "111111"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAPendingEnrollment_RedirectsToSetup()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", PendingSignInJson(requiresEnrollment: true));

        var result = await controller.UnifiedLogin(new UnifiedLoginVm { TwoFactorCode = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.TwoFactorSetup), redirect.ActionName);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAnAllowListedButUnknownSuperAdmin_ShowsTheError()
    {
        const string email = "missing-s19@example.test";
        SuperAdminIdentityPolicy.Configure(email);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = email, Credential = "secret"
        });

        Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public void ChooseContext_Get_WithMalformedSessionData_RedirectsToLogin()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("ctx_token-bad", "{not valid json");

        var result = controller.ChooseContext("token-bad");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }
}
