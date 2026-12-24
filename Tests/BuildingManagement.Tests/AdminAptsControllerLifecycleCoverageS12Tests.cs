using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the remaining lifecycle and edit actions of <see cref="AdminAptsController"/>:
/// close/disable/enable edge cases, return-URL handling and the successful edit save.
/// </summary>
public sealed class AdminAptsControllerLifecycleCoverageS12Tests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly Mock<IAuditLogger> _audit = new();

    public AdminAptsControllerLifecycleCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task CloseApartment_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().CloseApartment("missing", "reason");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task CloseApartment_WhenAlreadyClosed_WithALocalReturnUrl_RedirectsToIt()
    {
        await SeedApartmentAsync(closed: true);
        var controller = CreateController();

        var result = await controller.CloseApartment("apt-1", "reason", returnUrl: "/AdminHome/Index");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/AdminHome/Index", redirect.Url);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CloseApartment_WhenOpen_WithAnExternalReturnUrl_RedirectsToAdminHome()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.CloseApartment(
            "apt-1", "reason", returnUrl: "https://evil.example/steal");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task DisableApartment_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().DisableApartment("missing", "reason");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DisableApartment_WhenEnabled_DisablesAndRedirects()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.DisableApartment("apt-1", "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        Assert.True(Assert.Single(building!.Apartments).Disabled);
    }

    [Fact]
    public async Task EnableApartment_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().EnableApartment("missing", "reason");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task EnableApartment_WhenAlreadyEnabled_RedirectsWithAnError()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.EnableApartment("apt-1", "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_WhenTheApartmentDoesNotExist_ReturnsNotFound()
    {
        await SeedApartmentAsync();

        var result = await CreateController().Edit("missing", "Owner", "", "", 0m, null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Post_WithValidData_UpdatesTheApartmentAndRedirects()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.Edit(
            "apt-1", "New Owner", "Label", "01000000009", 250m, "note", "owner@example.test");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminAptsController.Edit), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        var apartment = Assert.Single(building!.Apartments);
        Assert.Equal("New Owner", apartment.Owner);
        Assert.Equal(250m, apartment.MonthlyFee);
        _audit.Verify(logger => logger.LogAsync(
            "apartment.updated", BuildingId, "apt-1", It.IsAny<string?>(), "admin",
            It.IsAny<object?>(), "info"), Times.Once);
    }

    private AdminAptsController CreateController()
    {
        var lifecycle = new ApartmentLifecycleService(
            _buildings, new WalletService(),
            new TargetNotificationsService(new TestDbContextFactory(_options)),
            _audit.Object, NullLogger<ApartmentLifecycleService>.Instance);
        var controller = new AdminAptsController(
            _buildings, lifecycle, qrSecurity: null!, targetQr: null!,
            welcome: null!, _audit.Object, recovery: null!);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId)
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext,
            RouteData = new Microsoft.AspNetCore.Routing.RouteData()
        };
        controller.Url = new UrlHelper(controller.ControllerContext);
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedApartmentAsync(bool closed = false, bool disabled = false)
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId,
            Name = "Tower",
            BuildingNumber = "1",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments =
            [
                new Apartment
                {
                    Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner",
                    Closed = closed, Disabled = disabled
                }
            ]
        });
        await using var db = new AppDbContext(_options);
        var entity = await db.Buildings.SingleAsync(x => x.Id == BuildingId);
        entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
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
