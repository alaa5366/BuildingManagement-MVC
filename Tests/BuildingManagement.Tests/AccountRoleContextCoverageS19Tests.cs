using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the role/account selection flow of Controllers/AccountController.Login.cs:
/// rendering pending choices, rejecting unknown or stale choices, and the
/// mandatory PIN change that can be bound to the selected context.
/// </summary>
public sealed class AccountRoleContextCoverageS19Tests
{
    private readonly AccountControllerFixtureCoverageS19 _fixture = new();

    private static AuthResult PendingContext(
        string uid, string role, string buildingId, string? phone = "01000000001",
        bool mustChangePin = false, Guid? tenantId = null, string? apartmentId = null,
        string securityStamp = "pending-stamp") => new()
    {
        Success = true,
        Uid = uid,
        Role = role,
        Name = "Pending User",
        Email = "pending@example.test",
        Phone = phone,
        UsesTargetIdentity = true,
        SecurityStamp = securityStamp,
        MustChangePin = mustChangePin,
        TenantId = tenantId,
        BuildingIds = new List<string> { buildingId },
        ApartmentId = apartmentId
    };

    private static void StartPending(
        AccountControllerFixtureCoverageS19 fixture, AccountController controller,
        params AuthResult[] contexts) =>
        new RoleContextSelectionService(fixture.CreateBuildings())
            .Start(controller.HttpContext.Session, contexts.ToList(), "acct:+201000000001");

    [Fact]
    public async Task SelectRoleContext_Get_WithAPendingSelection_RendersTheOptions()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var account = await _fixture.SeedAccountAsync("01000000005", "555555", "Dual Role");
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "resident", 2,
            seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddOccupancyAsync(account.PersonId, seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "admin", 1, seeded.BuildingId);
        var controller = _fixture.CreateController();
        await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = account.Phone, Credential = account.Pin
        });

        var result = await controller.SelectRoleContext();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<RoleContextSelectionVm>(view.Model);
        Assert.Equal(2, model.Contexts.Count);
        Assert.False(string.IsNullOrEmpty(model.SessionToken));
        Assert.Equal("no-store, no-cache, max-age=0",
            controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task SelectRoleContext_Post_WithAnUnknownContext_RedirectsBackToSelection()
    {
        var controller = _fixture.CreateController();
        StartPending(_fixture, controller,
            PendingContext(Guid.NewGuid().ToString("D"), "admin", "building-1"),
            PendingContext(Guid.NewGuid().ToString("D"), "resident", "building-1"));
        var token = controller.HttpContext.Session.GetString("role_ctx_token");

        var result = await controller.SelectRoleContext(token!, "missing-context");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.SelectRoleContext), redirect.ActionName);
    }

    [Fact]
    public async Task SelectRoleContext_Post_WhenTheContextIsStale_RedirectsToLogin()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var account = await _fixture.SeedAccountAsync("01000000006", "666666", "Dual Role");
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "resident", 2,
            seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddOccupancyAsync(account.PersonId, seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "admin", 1, seeded.BuildingId);
        await _fixture.AddTenantMembershipAsync(tenantId, account.AccountId);
        var controller = _fixture.CreateController();
        await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = account.Phone, Credential = account.Pin
        });
        var token = controller.HttpContext.Session.GetString("role_ctx_token")!;
        await using (var db = await _fixture.CreateDbContextAsync())
        {
            var stored = await db.UserAccounts.SingleAsync(item => item.AccountId == account.AccountId);
            stored.SecurityStamp = "rotated-stamp";
            await db.SaveChangesAsync();
        }

        var result = await controller.SelectRoleContext(
            token, "admin:" + account.AccountId.ToString("D") + ":" + seeded.BuildingId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("role_ctx_" + token));
    }

    [Fact]
    public async Task SelectRoleContext_Post_WithAnAuthorizedAdminContext_RedirectsToAdminHome()
    {
        var tenantId = await _fixture.SeedTenantAsync();
        var seeded = await _fixture.SeedBuildingAsync(tenantId: tenantId);
        var account = await _fixture.SeedAccountAsync("01000000007", "777777", "Dual Role");
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "resident", 2,
            seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddOccupancyAsync(account.PersonId, seeded.BuildingId, seeded.ApartmentId);
        await _fixture.AddRoleAssignmentAsync(account.AccountId, "admin", 1, seeded.BuildingId);
        await _fixture.AddTenantMembershipAsync(tenantId, account.AccountId);
        var authentication = new CapturingAuthenticationServiceCoverageS19();
        var controller = _fixture.CreateController(authentication: authentication);
        await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = account.Phone, Credential = account.Pin
        });
        var token = controller.HttpContext.Session.GetString("role_ctx_token")!;

        var result = await controller.SelectRoleContext(
            token, "admin:" + account.AccountId.ToString("D") + ":" + seeded.BuildingId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        Assert.NotNull(authentication.SignedInPrincipal);
    }

    [Fact]
    public async Task SelectRoleContext_Post_WithAMandatoryPinChangeWithoutAPhone_RedirectsToLogin()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var admin = await _fixture.SeedAdminAsync(seeded.BuildingId);
        var controller = _fixture.CreateController();
        StartPending(_fixture, controller,
            PendingContext(admin.AccountId.ToString("D"), "admin", seeded.BuildingId,
                phone: null, mustChangePin: true, securityStamp: admin.SecurityStamp),
            PendingContext(Guid.NewGuid().ToString("D"), "resident", seeded.BuildingId));
        var token = controller.HttpContext.Session.GetString("role_ctx_token")!;

        var result = await controller.SelectRoleContext(
            token, "admin:" + admin.AccountId.ToString("D") + ":" + seeded.BuildingId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("role_ctx_" + token));
    }

    [Fact]
    public async Task SelectRoleContext_Post_WithAMandatoryPinChange_StartsTheChallenge()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var admin = await _fixture.SeedAdminAsync(seeded.BuildingId);
        var tenantId = Guid.NewGuid();
        var controller = _fixture.CreateController();
        StartPending(_fixture, controller,
            PendingContext(admin.AccountId.ToString("D"), "admin", seeded.BuildingId,
                mustChangePin: true, tenantId: tenantId, securityStamp: admin.SecurityStamp),
            PendingContext(Guid.NewGuid().ToString("D"), "resident", seeded.BuildingId));

        var result = await controller.SelectRoleContext(
            controller.HttpContext.Session.GetString("role_ctx_token")!,
            "admin:" + admin.AccountId.ToString("D") + ":" + seeded.BuildingId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
        Assert.Equal(admin.AccountId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_account"));
        Assert.Equal("admin", controller.HttpContext.Session.GetString("resident_pin_change_role"));
        Assert.Equal(tenantId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_tenant"));
    }

    [Fact]
    public void ChooseContext_Get_WithoutAFullName_UsesTheUserLabel()
    {
        var controller = _fixture.CreateController();
        controller.HttpContext.Session.SetString("ctx_token-min", JsonSerializer.Serialize(new
        {
            Contexts = new[] { new UserContext { Id = "ctx-1", Type = "resident" } }
        }));

        var result = controller.ChooseContext("token-min");

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ChooseContextVm>(view.Model);
        Assert.False(string.IsNullOrEmpty(model.FullName));
    }
}
