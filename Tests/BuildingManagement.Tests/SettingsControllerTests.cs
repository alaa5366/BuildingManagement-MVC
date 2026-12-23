using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the settings router and the role-scoped settings screens: role-based
/// redirects, building-scope guards and the own-settings validation.
/// </summary>
public sealed class SettingsControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly SettingsService _settings;

    public SettingsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("settings-controller-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        _settings = new SettingsService(
            factory, audit.Object, _buildings,
            new AesEncryptionService(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
                }).Build()),
            new BcryptPasswordHasher(), NullLogger<SettingsService>.Instance);
    }

    private SettingsController CreateController(string role, string? buildingId = null, string? apartmentId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Role, role),
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartmentId", apartmentId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new SettingsController(
            _settings, _buildings,
            new TwoFactorService(new TestDbContextFactory(_options),
                new AesEncryptionService(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
                    }).Build()),
                NullLogger<TwoFactorService>.Instance),
            NullLogger<SettingsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    [Theory]
    [InlineData("superadmin", nameof(SettingsController.Global))]
    [InlineData("admin", nameof(SettingsController.Building))]
    [InlineData("resident", nameof(SettingsController.Own))]
    public void Index_RoutesByRole(string role, string expectedAction)
    {
        var result = CreateController(role).Index();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(expectedAction, redirect.ActionName);
    }

    [Fact]
    public async Task Global_Get_ReturnsTheGlobalSettings()
    {
        var result = await CreateController("superadmin").Global();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Building_Get_AsSuperAdminWithoutAnId_AsksToChooseABuilding()
    {
        var result = await CreateController("superadmin").Building(null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("ChooseBuilding", view.ViewName);
    }

    [Fact]
    public async Task Building_Get_AsSuperAdminForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController("superadmin").Building("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Building_Get_AsAdminWithoutABuildingClaim_Forbids()
    {
        var result = await CreateController("admin").Building(null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Building_Get_AsAdmin_ReturnsTheSettingsOfItsOwnBuilding()
    {
        await _buildings.SaveFullAsync(new Building { Id = "b1", Name = "Tower" });

        var result = await CreateController("admin", buildingId: "b1").Building(null);

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Building_Post_AsAdminForAnotherBuilding_Forbids()
    {
        var result = await CreateController("admin", buildingId: "b1")
            .Building("b2", new BuildingSettings());

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Building_Post_AsSuperAdmin_SavesAndRedirects()
    {
        await _buildings.SaveFullAsync(new Building { Id = "b1", Name = "Tower" });
        var controller = CreateController("superadmin");

        var result = await controller.Building("b1", new BuildingSettings
        {
            DisplayName = "Tower Renamed", Currency = "EGP", InvoiceDayOfMonth = 5
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Building), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var saved = await _settings.GetBuildingAsync("b1");
        Assert.Equal("Tower Renamed", saved.DisplayName);
    }

    [Fact]
    public async Task Own_Get_AsResident_ReturnsTheOwnSettings()
    {
        var result = await CreateController("resident", buildingId: "b1", apartmentId: "a1").Own();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Own_Post_WithAnInvalidPinChange_RedirectsWithAnError()
    {
        var controller = CreateController("resident", buildingId: "b1", apartmentId: "a1");

        var result = await controller.Own(new OwnSettings
        {
            DisplayName = "Resident",
            NewPin = "123",
            ConfirmNewPin = "123"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SettingsController.Own), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
