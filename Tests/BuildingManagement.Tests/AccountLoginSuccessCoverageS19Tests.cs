using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the successful sign-in paths of Controllers/AccountController.Login.cs:
/// resident, admin, super admin, unified login, mandatory PIN change and the
/// tenant-boundary rejection that happens after credentials are accepted.
/// </summary>
[Collection("SuperAdmin configuration")]
public sealed class AccountLoginSuccessCoverageS19Tests
{
    private readonly AccountControllerFixtureCoverageS19 _fixture = new();

    [Fact]
    public async Task LoginResident_Post_WithAValidResident_RedirectsToResidentHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddTenantMembershipAsync(tenantId, resident.AccountId);
        var authentication = new CapturingAuthenticationServiceCoverageS19();
        var controller = _fixture.CreateController(authentication: authentication);

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = seeded.BuildingId, FloorId = seeded.FloorId, AptId = seeded.ApartmentId,
            Phone = resident.Phone, Pin = resident.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
        Assert.NotNull(authentication.SignedInPrincipal);
    }

    [Fact]
    public async Task LoginResident_Post_WhenThePinMustChange_RedirectsToChangePin()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(
            seeded.BuildingId, seeded.ApartmentId, mustChangePin: true);
        var controller = _fixture.CreateController();

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = seeded.BuildingId, FloorId = seeded.FloorId, AptId = seeded.ApartmentId,
            Phone = resident.Phone, Pin = resident.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
        Assert.Equal(resident.AccountId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_account"));
    }

    [Fact]
    public async Task LoginResident_Post_WithoutATenantForTheBuilding_RedirectsToAccessDenied()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        var controller = _fixture.CreateController();

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = seeded.BuildingId, FloorId = seeded.FloorId, AptId = seeded.ApartmentId,
            Phone = resident.Phone, Pin = resident.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("AccessDenied", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
    }

    [Fact]
    public async Task LoginAdmin_Post_WithAValidAdmin_RedirectsToAdminHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var admin = await _fixture.SeedAdminAsync(seeded.BuildingId);
        await _fixture.AddTenantMembershipAsync(tenantId, admin.AccountId);
        var authentication = new CapturingAuthenticationServiceCoverageS19();
        var controller = _fixture.CreateController(authentication: authentication);

        var result = await controller.LoginAdmin(new AdminLoginVm
        {
            BuildingId = seeded.BuildingId, Phone = admin.Phone, Pin = admin.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        Assert.NotNull(authentication.SignedInPrincipal);
    }

    [Fact]
    public async Task LoginAdmin_Post_WhenThePinMustChange_RedirectsToChangePin()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var admin = await _fixture.SeedAdminAsync(seeded.BuildingId, mustChangePin: true);
        var controller = _fixture.CreateController();

        var result = await controller.LoginAdmin(new AdminLoginVm
        {
            BuildingId = seeded.BuildingId, Phone = admin.Phone, Pin = admin.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
    }

    [Fact]
    public async Task LoginSuperAdmin_Post_WithAnAllowListedIdentity_RedirectsToSuperAdminHome()
    {
        const string email = "root-s19@example.test";
        SuperAdminIdentityPolicy.Configure(email);
        var superAdmin = await _fixture.SeedSuperAdminAsync(email);
        var authentication = new CapturingAuthenticationServiceCoverageS19();
        var controller = _fixture.CreateController(authentication: authentication);

        var result = await controller.LoginSuperAdmin(new SuperAdminLoginVm
        {
            Email = email, Password = superAdmin.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("SuperAdminHome", redirect.ControllerName);
        Assert.NotNull(authentication.SignedInPrincipal);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAResident_RedirectsToResidentHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var resident = await _fixture.SeedResidentAsync(seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddTenantMembershipAsync(tenantId, resident.AccountId, TenantMembershipRole.Viewer);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = resident.Phone, Credential = resident.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithSeveralContexts_RedirectsToRoleSelection()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var account = await _fixture.SeedAccountAsync("01000000005", "555555", "Dual Role");
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "resident", 2,
            seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddOccupancyAsync(account.PersonId, seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "admin", 1, seeded.BuildingId);
        await _fixture.AddTenantMembershipAsync(tenantId, account.AccountId);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = account.Phone, Credential = account.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.SelectRoleContext), redirect.ActionName);
        Assert.False(string.IsNullOrEmpty(
            controller.HttpContext.Session.GetString("role_ctx_token")));
    }

    [Fact]
    public async Task UnifiedLogin_Post_WhenThePinMustChange_RedirectsToChangePin()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var resident = await _fixture.SeedResidentAsync(
            seeded.BuildingId, seeded.ApartmentId, mustChangePin: true);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = resident.Phone, Credential = resident.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
        Assert.Equal(resident.AccountId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_account"));
        Assert.Equal(seeded.BuildingId,
            controller.HttpContext.Session.GetString("resident_pin_change_building"));
        Assert.Equal(seeded.ApartmentId,
            controller.HttpContext.Session.GetString("resident_pin_change_apartment"));
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithATenantBillingContext_RedirectsToTenantBilling()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var billing = await _fixture.SeedTenantBillingAsync(tenantId);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = billing.Phone, Credential = billing.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("TenantBilling", redirect.ControllerName);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAnAllowListedSuperAdmin_RedirectsToSuperAdminHome()
    {
        const string email = "root-unified-s19@example.test";
        SuperAdminIdentityPolicy.Configure(email);
        var superAdmin = await _fixture.SeedSuperAdminAsync(email);
        var controller = _fixture.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = email, Credential = superAdmin.Pin
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("SuperAdminHome", redirect.ControllerName);
    }
}
