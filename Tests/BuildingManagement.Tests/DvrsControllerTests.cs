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

    [Fact]
    public async Task Create_Post_ForAnotherBuilding_Forbids()
    {
        await SeedBuildingAsync();

        var result = await CreateController("admin", BuildingId)
            .Create("other-building", "DVR", "192.168.1.50", 554, "brand", "user", "pass");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Create_Post_WithAPublicIp_ShowsTheValidationError()
    {
        await SeedBuildingAsync();
        var controller = CreateController("admin", BuildingId);

        var result = await controller.Create(
            BuildingId, "DVR", "8.8.8.8", 554, "brand", "user", "pass");

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Edit_Get_ForAnUnknownDvr_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Edit(Guid.NewGuid().ToString("N"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Details_ForAnUnknownDvr_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Details(Guid.NewGuid().ToString("N"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Delete_ForAnUnknownDvr_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Delete(Guid.NewGuid().ToString("N"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteCamera_ForAnUnknownDvr_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId)
            .DeleteCamera("camera-1", Guid.NewGuid().ToString("N"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteCamera_ForACameraThatDoesNotBelongToTheDvr_ReturnsNotFound()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", BuildingId)
            .DeleteCamera("camera-of-another-dvr", _dvrId.ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task AddCamera_WithAnInvalidChannel_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();
        var controller = CreateController("admin", BuildingId);

        var result = await controller.AddCamera(_dvrId.ToString("D"), "Camera", channel: 0, rtspPath: null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DvrsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Get_ForADvrOfAnotherBuilding_Forbids()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", "other-building").Edit(_dvrId.ToString("N"));

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Details_ForADvrOfAnotherBuilding_Forbids()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", "other-building").Details(_dvrId.ToString("N"));

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Delete_ForADvrOfAnotherBuilding_Forbids()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", "other-building").Delete(_dvrId.ToString("N"));

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Details_ForTheOwningBuilding_ReturnsTheDvr()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", BuildingId).Details(_dvrId.ToString("N"));

        var view = Assert.IsType<ViewResult>(result);
        var dvr = Assert.IsType<DvrEntity>(view.Model);
        Assert.Equal(_dvrId.ToString("N"), dvr.Id);
        Assert.Equal("Tower", view.ViewData["BuildingName"]);
        Assert.Equal("1", view.ViewData["BuildingNumber"]);
    }

    [Fact]
    public async Task Edit_Get_ForTheOwningBuilding_ReturnsTheDvr()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync();

        var result = await CreateController("admin", BuildingId).Edit(_dvrId.ToString("N"));

        var view = Assert.IsType<ViewResult>(result);
        var dvr = Assert.IsType<DvrEntity>(view.Model);
        Assert.Equal(_dvrId.ToString("N"), dvr.Id);
        Assert.Equal("Tower", view.ViewData["BuildingName"]);
    }

    private DvrsController CreateController(string role, string? buildingId = null)
    {
        var controller = new DvrsController(_dvrs, mediamtx: null!,
            NullLogger<DvrsController>.Instance);
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            httpContext, new Moq.Mock<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    private Guid _dvrId;

    private async Task SeedDeviceAsync()
    {
        await using var db = new AppDbContext(_options);
        _dvrId = Guid.NewGuid();
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = _dvrId, BuildingId = BuildingId, Name = "DVR",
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
