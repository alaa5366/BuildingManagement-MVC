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

public sealed class PermissionsControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly AdminManagementService _admins;

    public PermissionsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _admins = new AdminManagementService(
            new TestDbContextFactory(_options), new BcryptPasswordHasher(), new TenantMembershipProvisioner());
    }

    [Fact]
    public async Task Index_ReturnsTheAdminListAndPermissionGroups()
    {
        var adminId = await SeedAdminAsync();
        var controller = CreateController();

        var result = await controller.Index(BuildingId);

        var view = Assert.IsType<ViewResult>(result);
        var admins = Assert.IsType<List<AppUserDoc>>(view.Model);
        var admin = Assert.Single(admins);
        Assert.Equal(adminId.ToString("D"), admin.Uid);
        Assert.NotNull(controller.ViewBag.AllPermissions);
        var grouped = Assert.IsType<Dictionary<AdminPermissions.PermissionCategory, List<string>>>(
            controller.ViewBag.GroupedPermissions);
        Assert.NotEmpty(grouped);
        Assert.Equal(BuildingId, controller.ViewBag.SelectedBuildingId);
    }

    [Fact]
    public async Task Toggle_ForAnUnknownAdmin_ReturnsNotFound()
    {
        var result = await CreateController().Toggle(Guid.NewGuid().ToString("D"), "any", true);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Toggle_AddsAndRemovesAPermission()
    {
        var adminId = await SeedAdminAsync();
        var controller = CreateController();
        var permission = AdminPermissions.All[0];

        var added = Assert.IsType<JsonResult>(await controller.Toggle(adminId.ToString("D"), permission, true));
        dynamic addedPayload = added.Value!;
        Assert.True(addedPayload.success);
        Assert.Equal(1, addedPayload.count);

        var removed = Assert.IsType<JsonResult>(await controller.Toggle(adminId.ToString("D"), permission, false));
        dynamic removedPayload = removed.Value!;
        Assert.True(removedPayload.success);
        Assert.Equal(0, removedPayload.count);
    }

    [Theory]
    [InlineData("full")]
    [InlineData("super")]
    [InlineData("financial")]
    [InlineData("maintenance")]
    [InlineData("unknown")]
    public async Task ApplyTemplate_AppliesTheTemplateAndRedirects(string template)
    {
        var adminId = await SeedAdminAsync();
        var controller = CreateController();

        var result = await controller.ApplyTemplate(adminId.ToString("D"), template);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PermissionsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    private PermissionsController CreateController()
    {
        var buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var controller = new PermissionsController(_admins, buildings);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                new Claim(ClaimTypes.Role, "superadmin")
            }, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<Guid> SeedAdminAsync()
    {
        var accountId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        var personId = Guid.NewGuid();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Admin User", PrimaryPhone = "+201000000001",
            CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "admin",
            ScopeType = 1, ScopeBuildingId = BuildingId,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
        return accountId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
