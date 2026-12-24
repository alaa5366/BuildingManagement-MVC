using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the role-context selection POST of AccountController: a selected
/// admin context with MFA enabled starts the second-factor challenge, stale contexts
/// are discarded, unknown selections return to the chooser, and a forced PIN change
/// starts the PIN challenge.
/// </summary>
public sealed class AccountSignInCoverageS20Tests
{
    private const string BuildingId = AccountControllerHarnessCoverageS20.BuildingId;

    private static AuthResult AdminContext(
        Guid accountId, string stamp, string buildingId, bool mustChangePin = false) => new()
    {
        Success = true,
        Uid = accountId.ToString("D"),
        Role = "admin",
        UsesTargetIdentity = true,
        SecurityStamp = stamp,
        MustChangePin = mustChangePin,
        Phone = "+201000000001",
        BuildingIds = new List<string> { buildingId }
    };

    [Fact]
    public async Task SelectRoleContext_WithMfaEnabledAdmin_StartsTheSecondFactor()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        await harness.SeedTenantMembershipAsync(tenantId, account.AccountId);
        await harness.EnableMfaAsync(account.AccountId);
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, account.SecurityStamp, BuildingId);
        var other = AdminContext(account.AccountId, account.SecurityStamp, "building-2");
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task SelectRoleContext_WithAStaleContext_RemovesPendingAndRedirects()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, "stale-stamp", BuildingId);
        var other = AdminContext(account.AccountId, "stale-stamp", "building-2");
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("role_ctx_" + token));
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task SelectRoleContext_WithAnAuthorizedAdmin_SignsInAndRedirects()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        await harness.SeedTenantMembershipAsync(tenantId, account.AccountId);
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, account.SecurityStamp, BuildingId);
        selected.Permissions = new List<string> { "admin.view" };
        var other = AdminContext(account.AccountId, account.SecurityStamp, "building-2");
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(),
                It.IsAny<System.Security.Claims.ClaimsPrincipal>(), It.IsAny<Microsoft.AspNetCore.Authentication.AuthenticationProperties?>()),
            Times.Once);
    }

    [Fact]
    public async Task SelectRoleContext_WhenTheSelectedBuildingHasNoTenant_RedirectsToAccessDenied()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        await using (var db = harness.Factory.CreateDbContext())
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(),
                AccountId = account.AccountId,
                RoleKey = "admin",
                ScopeType = 1,
                ScopeBuildingId = "building-2",
                ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, account.SecurityStamp, "building-2");
        var other = AdminContext(account.AccountId, account.SecurityStamp, BuildingId);
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("AccessDenied", redirect.ActionName);
        Assert.Equal("Home", redirect.ControllerName);
    }

    [Fact]
    public async Task SelectRoleContext_WithATenantBillingContext_SignsInWithTheTenantRoleClaim()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        var account = await harness.SeedAccountAsync("tenantbilling");
        await harness.SeedTenantMembershipAsync(tenantId, account.AccountId);
        var controller = harness.CreateController();
        var selected = new AuthResult
        {
            Success = true,
            Uid = account.AccountId.ToString("D"),
            Role = "tenantbilling",
            UsesTargetIdentity = true,
            SecurityStamp = account.SecurityStamp,
            TenantId = tenantId,
            TenantRole = "Owner"
        };
        var other = new AuthResult
        {
            Success = true,
            Uid = account.AccountId.ToString("D"),
            Role = "tenantbilling",
            UsesTargetIdentity = true,
            SecurityStamp = account.SecurityStamp,
            TenantId = Guid.NewGuid(),
            TenantRole = "Owner"
        };
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("TenantBilling", redirect.ControllerName);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(),
                It.Is<System.Security.Claims.ClaimsPrincipal>(principal =>
                    principal.HasClaim("tenant_role", "Owner")),
                It.IsAny<Microsoft.AspNetCore.Authentication.AuthenticationProperties?>()),
            Times.Once);
    }

    [Fact]
    public async Task SelectRoleContext_WithAnUnknownContextId_RedirectsBackToTheChooser()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, account.SecurityStamp, BuildingId);
        var other = AdminContext(account.AccountId, account.SecurityStamp, "building-2");
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(token, "missing-context");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.SelectRoleContext), redirect.ActionName);
    }

    [Fact]
    public async Task SelectRoleContext_WhenPinChangeIsRequired_StartsThePinChallenge()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        await harness.SeedBuildingAsync();
        var account = await harness.SeedAccountAsync("admin", BuildingId);
        var controller = harness.CreateController();
        var selected = AdminContext(account.AccountId, account.SecurityStamp, BuildingId, mustChangePin: true);
        var other = AdminContext(account.AccountId, account.SecurityStamp, "building-2", mustChangePin: true);
        var token = harness.RoleContexts.Start(
            controller.HttpContext.Session, new List<AuthResult> { selected, other }, "acct:test");

        var result = await controller.SelectRoleContext(
            token, RoleContextSelectionService.GetContextId(selected));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChangePin), redirect.ActionName);
        Assert.Equal(account.AccountId.ToString("D"),
            controller.HttpContext.Session.GetString("resident_pin_change_account"));
    }
}
