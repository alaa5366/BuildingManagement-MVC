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

namespace BuildingManagement.Tests;

public sealed class AdminAptsControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;

    public AdminAptsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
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

    private AdminAptsController CreateController(bool impersonated = false)
    {
        var controller = new AdminAptsController(
            _buildings,
            apartmentLifecycle: null!,
            qrSecurity: null!,
            targetQr: null!,
            welcome: null!,
            auditLogger: null!,
            recovery: null!);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId)
        };
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
        return controller;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
