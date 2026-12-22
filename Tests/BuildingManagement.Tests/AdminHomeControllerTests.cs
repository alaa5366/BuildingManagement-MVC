using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class AdminHomeControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private readonly DbContextOptions<AppDbContext> _options;

    public AdminHomeControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task Index_WithoutBuildingClaim_ReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var controller = CreateController(BuildingId);

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WithABuilding_ReturnsTheMapViewModel()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<BuildingMapViewModels>(view.Model);
        Assert.Equal(BuildingId, model.Building.Id);
        Assert.True((bool)view.ViewData["HasWalletFeature"]!);
        Assert.True((bool)view.ViewData["HasPresenceFeature"]!);
        Assert.True((bool)view.ViewData["HasQrFeature"]!);
        Assert.True((bool)view.ViewData["HasReportsFeature"]!);
        Assert.True((bool)view.ViewData["HasDvrFeature"]!);
        Assert.True((bool)view.ViewData["HasResidentFeature"]!);
        Assert.False(string.IsNullOrEmpty(model.CurrentMonth));
        Assert.Equal(1, model.Stats.AptsCount);
    }

    [Fact]
    public async Task ApartmentDetails_WithoutBuildingClaim_ReturnsUnauthorized()
    {
        var controller = CreateController();

        var result = await controller.ApartmentDetails(ApartmentId);

        Assert.IsType<UnauthorizedResult>(result);
    }

    [Fact]
    public async Task ApartmentDetails_ForAnUnknownApartment_ReturnsNotFound()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.ApartmentDetails("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ApartmentDetails_ForAnExistingApartment_ReturnsThePartialView()
    {
        await SeedBuildingAsync();
        var controller = CreateController(BuildingId);

        var result = await controller.ApartmentDetails(ApartmentId);

        var partial = Assert.IsType<PartialViewResult>(result);
        Assert.Equal("_ApartmentDetailsModal", partial.ViewName);
        var model = Assert.IsType<ApartmentDetailsVm>(partial.Model);
        Assert.Equal(ApartmentId, model.AptId);
        Assert.Equal(BuildingId, model.BuildingId);
        Assert.True((bool)controller.ViewData["HasWalletFeature"]!);
        Assert.True((bool)controller.ViewData["HasPresenceFeature"]!);
        Assert.True((bool)controller.ViewData["HasQrFeature"]!);
        Assert.True((bool)controller.ViewData["HasInvoicesFeature"]!);
        Assert.True((bool)controller.ViewData["HasWhatsAppFeature"]!);
        Assert.True((bool)controller.ViewData["HasResidentFeature"]!);
    }

    private AdminHomeController CreateController(string? buildingId = null)
    {
        var factory = new TestDbContextFactory(_options);
        var wallet = new TargetWalletReadService(factory);
        var map = new BuildingMapService(wallet, new PresenceService(factory, NullLogger<PresenceService>.Instance));
        var controller = new AdminHomeController(wallet, map, new TenantFeatureEntitlementService(factory));

        var claims = new List<Claim> { new(ClaimTypes.Role, "admin") };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, Number = 5, Owner = "Owner",
            Phone = "+201000000001", MonthlyFee = 250m
        });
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
