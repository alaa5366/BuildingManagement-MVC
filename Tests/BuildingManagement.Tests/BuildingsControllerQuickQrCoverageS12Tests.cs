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
/// Covers <see cref="BuildingsController.GenerateQuickQr"/>: authorization, option validation,
/// missing records and the successful token payload.
/// </summary>
public sealed class BuildingsControllerQuickQrCoverageS12Tests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly QrSecurityService _qrSecurity;

    public BuildingsControllerQuickQrCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        _qrSecurity = new QrSecurityService(factory, configuration, NullLogger<QrSecurityService>.Instance);
    }

    [Fact]
    public async Task GenerateQuickQr_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building")
            .GenerateQuickQr(id, "apt-1", 15, oneTime: true, maxUses: 1, _qrSecurity);

        Assert.IsType<ForbidResult>(result);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1441, 1)]
    [InlineData(15, 0)]
    [InlineData(15, 1001)]
    public async Task GenerateQuickQr_WithInvalidOptions_ReturnsBadRequest(int validityMinutes, int maxUses)
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController()
            .GenerateQuickQr(id, "apt-1", validityMinutes, oneTime: false, maxUses, _qrSecurity);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task GenerateQuickQr_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController()
            .GenerateQuickQr("missing", "apt-1", 15, oneTime: true, maxUses: 1, _qrSecurity);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GenerateQuickQr_ForAnUnknownApartment_ReturnsNotFound()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController()
            .GenerateQuickQr(id, "missing-apt", 15, oneTime: true, maxUses: 1, _qrSecurity);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GenerateQuickQr_ForAKnownApartment_ReturnsTheTokenJson()
    {
        var id = await SeedBuildingAsync();
        var controller = CreateController();
        controller.ControllerContext.HttpContext.Request.Scheme = "https";
        controller.ControllerContext.HttpContext.Request.Host = new HostString("example.test");

        var result = await controller.GenerateQuickQr(
            id, "apt-1", validityMinutes: 15, oneTime: true, maxUses: 5, _qrSecurity);

        var json = JsonSerializer.SerializeToElement(Assert.IsType<JsonResult>(result).Value);
        Assert.True(json.GetProperty("success").GetBoolean());
        Assert.StartsWith("v2.", json.GetProperty("token").GetString());
        Assert.Contains("/Account/QuickLogin?token=", json.GetProperty("url").GetString());
        Assert.Equal(15, json.GetProperty("expiresIn").GetInt32());
        Assert.True(json.GetProperty("oneTime").GetBoolean());
        Assert.Equal(1, json.GetProperty("maxUses").GetInt32());
    }

    private BuildingsController CreateController(string role = "superadmin", string? buildingId = null)
    {
        var controller = new BuildingsController(
            _buildings, new QrCodePdfService(), structure: null!, new BuildingCommandService(_buildings));
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, role)
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<string> SeedBuildingAsync()
    {
        var id = Guid.NewGuid().ToString("N");
        await _buildings.SaveFullAsync(new Building
        {
            Id = id,
            Name = "Tower",
            BuildingNumber = "1",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 2 }],
            Apartments = [new Apartment { Id = "apt-1", FloorId = "f1", Number = 7, Owner = "Owner" }]
        });
        return id;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
