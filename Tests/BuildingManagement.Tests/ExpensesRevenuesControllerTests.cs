using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class ExpensesRevenuesControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;

    public ExpensesRevenuesControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task Expenses_Index_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateExpensesController().Index(null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Expenses_Index_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateExpensesController(BuildingId).Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Expenses_Index_ReturnsThePagedExpenses()
    {
        await SeedBuildingAsync();
        var controller = CreateExpensesController(BuildingId);

        var result = await controller.Index("2026-12");

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<PagedResult<Expense>>(view.Model);
        Assert.Equal("2026-12", controller.ViewBag.Month);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.NotNull(controller.ViewBag.Categories);
        Assert.NotNull(controller.ViewBag.Total);
        var routeValues = Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
        Assert.Equal("2026-12", routeValues["month"]);
    }

    [Fact]
    public async Task Expenses_Index_WithoutAMonth_UsesTheCurrentPeriod()
    {
        await SeedBuildingAsync();
        var controller = CreateExpensesController(BuildingId);

        var result = await controller.Index(null);

        Assert.IsType<ViewResult>(result);
        Assert.False(string.IsNullOrEmpty((string?)controller.ViewBag.Month));
    }

    [Fact]
    public async Task Revenues_Index_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateRevenuesController().Index(null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Revenues_Index_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateRevenuesController(BuildingId).Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Revenues_Index_ReturnsThePagedRevenues()
    {
        await SeedBuildingAsync();
        var controller = CreateRevenuesController(BuildingId);

        var result = await controller.Index("2026-12");

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<PagedResult<Revenue>>(view.Model);
        Assert.Equal("2026-12", controller.ViewBag.Month);
        Assert.NotNull(controller.ViewBag.Building);
    }

    private ExpensesController CreateExpensesController(string? buildingId = null)
    {
        var factory = new TestDbContextFactory(_options);
        var controller = new ExpensesController(
            new TargetWalletReadService(factory),
            new TargetFinanceReadService(factory),
            financeWorkflow: null!,
            identityResolver: null!,
            NullLogger<ExpensesController>.Instance);
        controller.ControllerContext = CreateContext(buildingId);
        return controller;
    }

    private RevenuesController CreateRevenuesController(string? buildingId = null)
    {
        var factory = new TestDbContextFactory(_options);
        var controller = new RevenuesController(
            new TargetWalletReadService(factory),
            new TargetFinanceReadService(factory),
            financeWorkflow: null!,
            identityResolver: null!,
            NullLogger<RevenuesController>.Instance);
        controller.ControllerContext = CreateContext(buildingId);
        return controller;
    }

    private static ControllerContext CreateContext(string? buildingId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin")
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        return new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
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
