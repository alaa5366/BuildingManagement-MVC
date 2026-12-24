using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// S13 coverage for the <see cref="AdminsController"/> account lifecycle actions:
/// PIN changes, deactivation, reactivation and deletion, including their error branches.
/// </summary>
public sealed class AdminsLifecycleCoverageS13Tests
{
    [Fact]
    public async Task ChangePin_WithAValidPin_SetsTheMessageAndRedirects()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var result = await controller.ChangePin(adminId, "654321");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Edit), redirect.ActionName);
        Assert.Equal(adminId, redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task ChangePin_WithAnInvalidPin_SetsTheErrorAndRedirects()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var result = await controller.ChangePin(adminId, "123");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Edit), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Deactivate_ForAKnownAdmin_DisablesTheAccount()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var result = await controller.Deactivate(adminId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var admin = await context.Admins.GetAdminAsync(adminId);
        Assert.NotNull(admin);
        Assert.True(admin.Disabled);
    }

    [Fact]
    public async Task Deactivate_ForAnUnknownAdmin_SetsTheError()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Deactivate(Guid.NewGuid().ToString("D"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Activate_AfterDeactivation_EnablesTheAccountAgain()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);
        await controller.Deactivate(adminId);

        var result = await controller.Activate(adminId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var admin = await context.Admins.GetAdminAsync(adminId);
        Assert.NotNull(admin);
        Assert.False(admin.Disabled);
    }

    [Fact]
    public async Task Activate_ForAnUnknownAdmin_SetsTheError()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Activate(Guid.NewGuid().ToString("D"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Delete_ForAKnownAdmin_RevokesAccessAndRedirects()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var result = await controller.Delete(adminId);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        Assert.Null(await context.Admins.GetAdminAsync(adminId));
        await using var db = context.CreateDb();
        Assert.All(await db.UserRoleAssignments.ToListAsync(), item => Assert.NotNull(item.RevokedAtUtc));
    }

    [Fact]
    public async Task Delete_ForAnUnknownAdmin_SetsTheError()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Delete(Guid.NewGuid().ToString("D"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private static AdminsController CreateController(AdminsCoverageS13Context context)
    {
        var controller = new AdminsController(context.Admins, context.Buildings);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "superadmin")
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }
}
