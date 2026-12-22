using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class DvrsControllerTests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly DvrService _dvrs;

    public DvrsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        _dvrs = new DvrService(new TestDbContextFactory(_options),
            new AesEncryptionService(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Encryption:SecretKey"] = "dvrs-tests-secret-key"
                }).Build()),
            NullLogger<DvrService>.Instance);
    }

    [Fact]
    public async Task Index_AsSuperAdminWithoutBuilding_ShowsTheBuildingChooser()
    {
        await SeedBuildingAsync();

        var result = await CreateController("superadmin").Index(null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("ChooseBuilding", view.ViewName);
        Assert.NotNull(view.Model);
    }

    [Fact]
    public async Task Index_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Index(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsTheDvrInventoryOfTheBuilding()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", BuildingId).Index(null);

        var view = Assert.IsType<ViewResult>(result);
        var devices = Assert.IsType<List<DvrEntity>>(view.Model);
        Assert.Single(devices);
        Assert.Equal("Tower", view.ViewData["BuildingName"]);
        Assert.Equal(BuildingId, view.ViewData["BuildingId"]);
    }

    [Fact]
    public async Task Index_AsSuperAdminForTheSelectedBuilding_ReturnsTheInventory()
    {
        await SeedBuildingAsync();

        var result = await CreateController("superadmin").Index(BuildingId);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<List<DvrEntity>>(view.Model);
    }

    [Fact]
    public async Task Create_Get_ValidatesTheBuildingScope()
    {
        await SeedBuildingAsync();
        var controller = CreateController("admin", BuildingId);

        Assert.IsType<ForbidResult>(await controller.Create("other-building"));
        Assert.IsType<NotFoundResult>(await CreateController("admin", "missing").Create("missing"));
        Assert.IsType<ViewResult>(await controller.Create(BuildingId));
    }

    private DvrsController CreateController(string role, string? buildingId = null)
    {
        var controller = new DvrsController(_dvrs, mediamtx: null!,
            NullLogger<DvrsController>.Instance);
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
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
        await db.SaveChangesAsync();
    }

    private async Task SeedDeviceAsync()
    {
        await using var db = new AppDbContext(_options);
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = Guid.NewGuid(), BuildingId = BuildingId, Name = "DVR",
            HostAddress = "192.168.1.50", Port = 554, IsActive = true, CreatedAtUtc = DateTime.UtcNow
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
