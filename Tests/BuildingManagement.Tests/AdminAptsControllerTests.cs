using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class AdminAptsControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly Mock<IAuditLogger> _audit = new();

    public AdminAptsControllerTests()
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
    public async Task Index_WhenTheBuildingExists_ReturnsTheBuilding()
    {
        await _buildings.SaveFullAsync(new Building { Id = BuildingId, Name = "Tower" });
        var controller = CreateController();

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var building = Assert.IsType<Building>(view.Model);
        Assert.Equal(BuildingId, building.Id);
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Theory]
    [InlineData(0, false, 10)]
    [InlineData(61, false, 10)]
    [InlineData(15, false, 0)]
    [InlineData(15, false, 101)]
    public async Task GenerateQuickQr_WithInvalidOptions_ReturnsBadRequest(
        int validityMinutes, bool oneTime, int maxUses)
    {
        var result = await CreateController().GenerateQuickQr("apt-1", validityMinutes, oneTime, maxUses);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GenerateRecoveryQr_ForAnImpersonatedSession_IsForbidden()
    {
        var controller = CreateController(impersonated: true);

        var result = await controller.GenerateRecoveryQr("apt-1");

        Assert.IsType<ForbidResult>(result);
        Assert.Equal("no-store, no-cache, max-age=0", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task CancelRecoveryQr_ForAnImpersonatedSession_IsForbidden()
    {
        var result = await CreateController(impersonated: true).CancelRecoveryQr("apt-1");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GenerateQuickQr_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().GenerateQuickQr("missing-apt", 15, oneTime: false, maxUses: 5);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Edit("apt-1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_WhenTheApartmentDoesNotExist_ReturnsNotFound()
    {
        await _buildings.SaveFullAsync(new Building { Id = BuildingId, Name = "Tower" });

        var result = await CreateController().Edit("missing-apt");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_WhenTheApartmentExists_ReturnsTheApartmentAndItsFloor()
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId, Name = "Tower",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner" }]
        });
        var controller = CreateController();

        var result = await controller.Edit("apt-1");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("apt-1", Assert.IsType<Apartment>(view.Model).Id);
        Assert.Equal("f1", Assert.IsType<Floor>(controller.ViewBag.Floor).Id);
    }

    [Fact]
    public async Task Edit_Post_WithAMissingBuilding_ReturnsNotFound()
    {
        var result = await CreateController().Edit("apt-1", "Owner", "", "", 0m, null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Post_WithAnEmptyOwner_RedirectsBackWithAnError()
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId, Name = "Tower",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner" }]
        });
        var controller = CreateController();

        var result = await controller.Edit("apt-1", "  ", "", "", 0m, null, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminAptsController.Edit), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_WithoutAConcurrencyToken_FailsSafelyInsteadOfOverwriting()
    {
        // The in-memory provider does not generate SQL Server rowversion values, so the
        // aggregate guard rejects the save. The controller must report the failure and
        // must not silently overwrite newer data.
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId, Name = "Tower",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Old Owner" }]
        });
        var controller = CreateController();

        var result = await controller.Edit("apt-1", "New Owner", "Label", "01000000001", 250m, "note", null);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        Assert.Equal("Old Owner", Assert.Single(building!.Apartments).Owner);
        _audit.Verify(logger => logger.LogAsync(
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()), Times.Never);
    }

    private AdminAptsController CreateController(
        bool impersonated = false, ApartmentLifecycleService? lifecycle = null)
    {
        var controller = new AdminAptsController(
            _buildings,
            apartmentLifecycle: lifecycle ?? null!,
            qrSecurity: null!,
            targetQr: new TargetQrService(new TestDbContextFactory(_options)),
            welcome: null!,
            auditLogger: _audit.Object,
            recovery: null!);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId)
        };
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            httpContext, new Moq.Mock<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>().Object);
        return controller;
    }

    private ApartmentLifecycleService CreateLifecycle() => new(
        _buildings, new WalletService(),
        new TargetNotificationsService(new TestDbContextFactory(_options)),
        _audit.Object, NullLogger<ApartmentLifecycleService>.Instance);

    private async Task SeedApartmentAsync(bool closed = false, bool disabled = false, bool withRowVersion = false)
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId, Name = "Tower",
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
        if (withRowVersion)
        {
            await using var db = new AppDbContext(_options);
            var entity = await db.Buildings.SingleAsync(x => x.Id == BuildingId);
            entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
            await db.SaveChangesAsync();
        }
    }

    [Fact]
    public async Task OpenApartment_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController(lifecycle: CreateLifecycle()).OpenApartment("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task OpenApartment_WhenAlreadyOpen_RedirectsWithAnError()
    {
        await SeedApartmentAsync();
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.OpenApartment("apt-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task OpenApartment_WhenClosed_OpensAndRedirects()
    {
        await SeedApartmentAsync(closed: true, withRowVersion: true);
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.OpenApartment("apt-1");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        Assert.False(Assert.Single(building!.Apartments).Closed);
    }

    [Fact]
    public async Task CloseApartment_WhenAlreadyClosed_RedirectsWithAnError()
    {
        await SeedApartmentAsync(closed: true);
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.CloseApartment("apt-1", "reason");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CloseApartment_WhenOpen_ClosesAndRedirects()
    {
        await SeedApartmentAsync(withRowVersion: true);
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.CloseApartment("apt-1", "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        var apartment = Assert.Single(building!.Apartments);
        Assert.True(apartment.Closed);
        Assert.Contains("reason", apartment.Notes);
    }

    [Fact]
    public async Task DisableApartment_WhenAlreadyDisabled_RedirectsWithAnError()
    {
        await SeedApartmentAsync(disabled: true);
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.DisableApartment("apt-1", "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task EnableApartment_WhenDisabled_EnablesAndRedirects()
    {
        await SeedApartmentAsync(disabled: true, withRowVersion: true);
        var controller = CreateController(lifecycle: CreateLifecycle());

        var result = await controller.EnableApartment("apt-1", "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(BuildingId);
        Assert.False(Assert.Single(building!.Apartments).Disabled);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
