using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// S13 coverage for <see cref="AdminsController"/>: the legacy index redirect, create and edit
/// form handling, including validation and service-failure branches.
/// </summary>
public sealed class AdminsCoverageS13Tests
{
    [Fact]
    public void Index_RedirectsToTheUnifiedAccountManagementPage()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = controller.Index(null, 1, 50);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AccountManagement", redirect.ControllerName);
    }

    [Fact]
    public void Index_WhileImpersonating_IsForbidden()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context, impersonated: true);

        var result = controller.Index(null, 1, 50);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Create_Get_ReturnsTheFormWithBuildingsAndPermissions()
    {
        using var context = new AdminsCoverageS13Context();
        await context.SeedBuildingAsync();
        var controller = CreateController(context);

        var view = Assert.IsType<ViewResult>(await controller.Create());

        Assert.NotNull(controller.ViewBag.Buildings);
        Assert.NotNull(controller.ViewBag.AllPermissions);
    }

    [Fact]
    public async Task Create_Post_WithMissingFields_ReturnsTheFormWithAnError()
    {
        using var context = new AdminsCoverageS13Context();
        await context.SeedBuildingAsync();
        var controller = CreateController(context);

        var result = await controller.Create("", "", "", "", new List<string>());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Buildings);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Create_Post_WhenTheServiceRejectsThePin_ReturnsTheFormWithAnError()
    {
        using var context = new AdminsCoverageS13Context();
        await context.SeedBuildingAsync();
        var controller = CreateController(context);

        var result = await controller.Create(
            "Admin User", "01000000001", "b1", "abc", new List<string>());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.AllPermissions);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Create_Post_WithValidInput_CreatesTheAdminAndRedirects()
    {
        using var context = new AdminsCoverageS13Context();
        await context.SeedBuildingAsync();
        var controller = CreateController(context);

        var result = await controller.Create(
            "Admin User", "01000000001", "b1", "123456", new List<string>());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        Assert.Single(await db.UserAccounts.ToListAsync());
        Assert.Contains(await db.UserRoleAssignments.ToListAsync(),
            item => item.RoleKey == "building-admin" && item.ScopeBuildingId == "b1");
    }

    [Fact]
    public async Task Edit_Get_ForAnUnknownAdmin_ReturnsNotFound()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Edit(Guid.NewGuid().ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_ForANonGuidId_ReturnsNotFound()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Edit("not-a-guid");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_ForAKnownAdmin_ReturnsTheForm()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var view = Assert.IsType<ViewResult>(await controller.Edit(adminId));

        Assert.IsType<AppUserDoc>(view.Model);
        Assert.NotNull(controller.ViewBag.Buildings);
        Assert.NotNull(controller.ViewBag.AllPermissions);
    }

    [Fact]
    public async Task Edit_Post_WithValidInput_UpdatesTheAdminAndRedirects()
    {
        using var context = new AdminsCoverageS13Context();
        var adminId = await context.SeedAdminAsync();
        var controller = CreateController(context);

        var result = await controller.Edit(
            adminId, "Updated Admin", "01000000002", true, new List<string>());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        Assert.Equal("Updated Admin", (await db.Persons.SingleAsync()).DisplayName);
    }

    [Fact]
    public async Task Edit_Post_WhenTheServiceThrows_ReturnsTheFormWithAnError()
    {
        using var context = new AdminsCoverageS13Context();
        var controller = CreateController(context);

        var result = await controller.Edit(
            Guid.NewGuid().ToString("D"), "Updated Admin", "01000000002", true, new List<string>());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Buildings);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private static AdminsController CreateController(
        AdminsCoverageS13Context context, bool impersonated = false)
    {
        var controller = new AdminsController(context.Admins, context.Buildings);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "superadmin")
        };
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }
}

/// <summary>Shared in-memory context for the AdminsController S13 coverage tests.</summary>
internal sealed class AdminsCoverageS13Context : IDisposable
{
    private readonly DbContextOptions<AppDbContext> _options;

    public AdminsCoverageS13Context()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Admins = new AdminManagementService(
            new TestDbContextFactory(_options), new BcryptPasswordHasher(), new TenantMembershipProvisioner());
        Buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
    }

    public AdminManagementService Admins { get; }
    public BuildingsService Buildings { get; }

    public AppDbContext CreateDb() => new(_options);

    public async Task SeedBuildingAsync(string id = "b1")
    {
        await using var db = CreateDb();
        db.Buildings.Add(new BuildingEntity { Id = id, Name = "Building " + id, BuildingNumber = id });
        await db.SaveChangesAsync();
    }

    public async Task<string> SeedAdminAsync()
    {
        await SeedBuildingAsync();
        return await Admins.CreateAdminAsync("Admin User", "01000000001", "b1", "123456",
            new List<string>(), Guid.NewGuid().ToString("D"));
    }

    public void Dispose()
    {
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
