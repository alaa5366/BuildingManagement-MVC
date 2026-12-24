using System.Security.Claims;
using System.Text.Json;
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

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the quick-QR generation and welcome-message actions of <see cref="AdminAptsController"/>
/// that are not exercised by the existing controller tests.
/// </summary>
public sealed class AdminAptsControllerQrCoverageS12Tests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly TargetQrService _targetQr;
    private readonly QrSecurityService _qrSecurity;
    private readonly ApartmentWelcomeService _welcome;

    public AdminAptsControllerQrCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        _targetQr = new TargetQrService(factory);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        _qrSecurity = new QrSecurityService(factory, configuration, NullLogger<QrSecurityService>.Instance);
        _welcome = new ApartmentWelcomeService(
            _targetQr, _qrSecurity, new QrGeneratorService(), new TargetWhatsAppService(factory));
    }

    [Fact]
    public async Task GenerateQuickQr_ForAnActiveApartment_ReturnsTheTokenJson()
    {
        await SeedApartmentAsync();
        var controller = CreateController();
        controller.ControllerContext.HttpContext.Request.Scheme = "https";
        controller.ControllerContext.HttpContext.Request.Host = new HostString("example.test");

        var result = await controller.GenerateQuickQr("apt-1", 15, oneTime: false, maxUses: 5);

        var json = JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(result).Value);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.StartsWith("v2.", json.GetProperty("token").GetString());
        Assert.Contains("https://example.test/Account/QuickLogin?token=", json.GetProperty("url").GetString());
        Assert.Equal(15, json.GetProperty("expiresIn").GetInt32());
        Assert.False(json.GetProperty("oneTime").GetBoolean());
        Assert.Equal(5, json.GetProperty("maxUses").GetInt32());
    }

    [Fact]
    public async Task GenerateWelcome_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().GenerateWelcome("apt-1", 24);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GenerateWelcome_WhenValidityIsTooLong_RedirectsWithAnError()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.GenerateWelcome("apt-1", validityHours: 100);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminAptsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task GenerateWelcome_ForAnActiveApartment_ReturnsTheWelcomeView()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.GenerateWelcome("apt-1", validityHours: 24);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("WelcomeMessage", view.ViewName);
        Assert.Equal("Tower", controller.ViewBag.BuildingName);
        Assert.Equal(3, controller.ViewBag.ApartmentNumber);
        Assert.Equal(24, controller.ViewBag.ValidityHours);
        Assert.False(string.IsNullOrEmpty(controller.ViewBag.QrBase64 as string));
        Assert.False(string.IsNullOrEmpty(controller.ViewBag.WhatsAppLink as string));
    }

    private AdminAptsController CreateController()
    {
        var controller = new AdminAptsController(
            _buildings,
            apartmentLifecycle: null!,
            _qrSecurity,
            _targetQr,
            _welcome,
            new Mock<IAuditLogger>().Object,
            recovery: null!);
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
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedApartmentAsync()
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
                    Id = "apt-1", FloorId = "f1", Number = 3,
                    Owner = "Owner", Phone = "01000000001"
                }
            ]
        });
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
