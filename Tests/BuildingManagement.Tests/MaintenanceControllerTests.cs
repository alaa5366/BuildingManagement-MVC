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
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class MaintenanceControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetMaintenanceService _maintenance;
    private readonly Mock<IAuditLogger> _audit = new();

    public MaintenanceControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        _maintenance = new TargetMaintenanceService(new TestDbContextFactory(_options));
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Index_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateController(buildingId: null).Index();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsThePagedMaintenanceRecords()
    {
        await SeedBuildingAsync();
        await _maintenance.AddAsync(BuildingId, "Leaking pipe", "Kitchen", "2026-12-01", 0m,
            "Plumber", "open", "admin");
        var controller = CreateController();

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var paged = Assert.IsType<PagedResult<MaintenanceRecord>>(view.Model);
        var record = Assert.Single(paged.Items);
        Assert.Equal("Leaking pipe", record.Title);
        Assert.Equal("Tower", controller.ViewBag.BuildingName);
        Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
    }

    [Fact]
    public async Task Add_CreatesTheRecordAndAuditsIt()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.Add("Broken elevator", "Lobby", "2026-12-10", "Elevator Co", "open");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var paged = await _maintenance.GetPageAsync(BuildingId, 1, 50);
        Assert.Contains(paged.Items, item => item.Title == "Broken elevator");
        _audit.Verify(logger => logger.LogAsync("maintenance.added", BuildingId, It.IsAny<string?>(),
            It.IsAny<string?>(), "admin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task Add_WithAnInvalidDate_ReportsAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.Add("Broken elevator", null, "10-12-2026", null, "open");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Update_ForAnUnknownRecord_ReturnsNotFound()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.Update(Guid.NewGuid().ToString("N"), "Title", null, "2026-12-01",
            0m, null, "open");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Delete_RemovesTheRecordAndReportsMissingOnes()
    {
        await SeedBuildingAsync();
        var created = await _maintenance.AddAsync(BuildingId, "Fix door", null, "2026-12-02", 0m,
            null, "open", "admin");
        var controller = CreateController();

        Assert.IsType<NotFoundResult>(await controller.Delete(Guid.NewGuid().ToString("N")));
        var result = await controller.Delete(created.Id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        Assert.Empty((await _maintenance.GetPageAsync(BuildingId, 1, 50)).Items);
    }

    [Fact]
    public async Task Update_WithAnInvalidDate_ReportsAnError()
    {
        await SeedBuildingAsync();
        var created = await _maintenance.AddAsync(BuildingId, "Fix door", null, "2026-12-02", 0m,
            null, "open", "admin");
        var controller = CreateController();

        var result = await controller.Update(created.Id, "Fix door", null, "02-12-2026", 0m, null, "open");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_ForAnUnknownRecord_ReturnsNotFound()
    {
        await SeedBuildingAsync();

        var result = await CreateController().AddToExpenses(Guid.NewGuid().ToString("N"), 100m);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Mutations_WithoutABuildingClaim_AreForbidden()
    {
        var created = await _maintenance.AddAsync(BuildingId, "Fix door", null, "2026-12-02", 0m,
            null, "open", "admin");
        var controller = CreateController(buildingId: null);

        Assert.IsType<ForbidResult>(await controller.Update(created.Id, "Fix door", null, "2026-12-02", 0m, null, "open"));
        Assert.IsType<ForbidResult>(await controller.Delete(created.Id));
        Assert.IsType<ForbidResult>(await controller.AddToExpenses(created.Id, 100m));
    }

    [Fact]
    public async Task AddToExpenses_WithAnUnknownActorAccount_Forbids()
    {
        await SeedBuildingAsync();
        var created = await _maintenance.AddAsync(BuildingId, "Fix door", null, "2026-12-02", 0m,
            null, "open", "admin");

        var result = await CreateController().AddToExpenses(created.Id, 100m);

        Assert.IsType<ForbidResult>(result);
    }

    private MaintenanceController CreateController(string? buildingId = BuildingId)
    {
        var controller = new MaintenanceController(
            _maintenance,
            targetFinance: null!,
            financeWorkflow: null!,
            identityResolver: new TargetAccountIdentityResolver(new TestDbContextFactory(_options)),
            notifications: null!,
            audit: _audit.Object,
            logger: NullLogger<MaintenanceController>.Instance);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new(ClaimTypes.Name, "admin")
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
