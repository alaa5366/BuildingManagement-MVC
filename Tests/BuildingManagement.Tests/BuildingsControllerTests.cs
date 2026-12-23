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

public sealed class BuildingsControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly BuildingStructureService _structure;

    public BuildingsControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var residents = new ResidentsService(
            new TestDbContextFactory(_options), new Moq.Mock<IAuditLogger>().Object,
            new BcryptPasswordHasher(), new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);
        _structure = new BuildingStructureService(_buildings, residents, NullLogger<BuildingStructureService>.Instance);
    }

    [Fact]
    public async Task Index_ReturnsThePagedBuildingSummaries()
    {
        await SeedBuildingAsync("Tower A");
        await SeedBuildingAsync("Tower B");
        var controller = CreateController("superadmin");

        var result = await controller.Index(page: 1, pageSize: 1);

        var view = Assert.IsType<ViewResult>(result);
        var paged = Assert.IsType<PagedResult<Building>>(view.Model);
        Assert.Single(paged.Items);
        Assert.Equal(2, paged.TotalItems);
        var routeValues = Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
        Assert.Equal("1", routeValues["pageSize"]);
    }

    [Fact]
    public void Create_Get_ReturnsTheForm()
    {
        var result = CreateController("superadmin").Create();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Create_Post_WithInvalidData_ReturnsTheFormWithAnError()
    {
        var controller = CreateController("superadmin");

        var result = await controller.Create(name: "x", buildingNumber: null, adminPin: "123",
            adminWhatsapp: "abc", logoUrl: null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.NotEmpty(controller.ModelState[string.Empty]!.Errors);
        _ = view;
    }

    [Fact]
    public async Task Details_AsSuperAdmin_ReturnsTheBuilding()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("superadmin");

        var result = await controller.Details(buildingId);

        var view = Assert.IsType<ViewResult>(result);
        var building = Assert.IsType<Building>(view.Model);
        Assert.Equal(buildingId, building.Id);
        Assert.Equal("Tower A", building.Name);
    }

    [Fact]
    public async Task Details_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController("superadmin").Details(Guid.NewGuid().ToString("N"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Details_AsAdmin_IsForbiddenForAnotherBuilding()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("admin", buildingId: "another-building");

        var result = await controller.Details(buildingId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Details_AsAdmin_ReturnsOwnBuilding()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("admin", buildingId);

        var result = await controller.Details(buildingId);

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Edit_Get_ForOwnBuilding_ReturnsTheBuilding()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("admin", buildingId);

        var result = await controller.Edit(buildingId);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<Building>(view.Model);
    }

    [Fact]
    public async Task QrCodes_ReturnsTheSheetOrNotFound()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("superadmin");

        Assert.IsType<ViewResult>(await controller.QrCodes(buildingId));
        Assert.IsType<NotFoundResult>(await controller.QrCodes("missing"));
    }

    [Fact]
    public async Task Delete_AsAdminForAnotherBuilding_IsForbidden()
    {
        var buildingId = await SeedBuildingAsync("Tower A");
        var controller = CreateController("admin", buildingId: "another-building");

        var result = await controller.Delete(buildingId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Edit_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync("Tower");

        var result = await CreateController("admin", buildingId: "some-other-building")
            .Edit(id, "Tower", null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Edit_WithAnInvalidName_ReturnsTheValidationView()
    {
        var id = await SeedBuildingAsync("Tower");
        var controller = CreateController("superadmin");

        var result = await controller.Edit(id, "", null, null, null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<Building>(view.Model);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Edit_WithValidData_RedirectsToDetails()
    {
        var id = await SeedBuildingAsync("Tower");
        // The in-memory provider does not generate rowversion values; seed an 8-byte token
        // so the aggregate concurrency guard accepts the update.
        await using (var db = new AppDbContext(_options))
        {
            var entity = await db.Buildings.SingleAsync(x => x.Id == id);
            entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
            await db.SaveChangesAsync();
        }
        var controller = CreateController("superadmin");

        var result = await controller.Edit(id, "Renamed Tower", "2", null, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BuildingsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task AddFloor_WithMismatchedResidentData_RedirectsWithAnError()
    {
        var id = await SeedBuildingAsync("Tower");
        var controller = CreateController("superadmin");

        var result = await controller.AddFloor(id, "Second", aptOwners: "A", aptPhones: "", aptPins: "");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddFloor_WithValidResidentData_CreatesTheFloor()
    {
        var id = await SeedBuildingAsync("Tower");
        // The in-memory provider does not generate rowversion values; seed an 8-byte
        // token so the aggregate concurrency guard accepts the write.
        await using (var db = new AppDbContext(_options))
        {
            var entity = await db.Buildings.SingleAsync(x => x.Id == id);
            entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
            await db.SaveChangesAsync();
        }
        var controller = CreateController("superadmin");

        var result = await controller.AddFloor(
            id, "Second", aptOwners: "Resident One", aptPhones: "01000000001", aptPins: "123456");

        Assert.IsType<RedirectToActionResult>(result);
        var building = await _buildings.GetByIdAsync(id);
        Assert.Contains(building!.Floors, floor => floor.Label == "Second");
    }

    [Fact]
    public async Task QrCodes_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController("superadmin").QrCodes("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task QrCodes_ForABuilding_ReturnsTheView()
    {
        var id = await SeedBuildingAsync("Tower");

        var result = await CreateController("superadmin").QrCodes(id);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<Building>(view.Model);
    }

    [Fact]
    public async Task Delete_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync("Tower");

        var result = await CreateController("admin", buildingId: "other-building").Delete(id);

        Assert.IsType<ForbidResult>(result);
    }

    private BuildingsController CreateController(string role, string? buildingId = null)
    {
        var controller = new BuildingsController(_buildings, qrPdf: null!, structure: _structure,
            commands: new BuildingCommandService(_buildings));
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
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            httpContext, new Moq.Mock<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>().Object);
        return controller;
    }

    private async Task<string> SeedBuildingAsync(string name)
    {
        var id = Guid.NewGuid().ToString("N");
        await _buildings.SaveFullAsync(new Building
        {
            Id = id,
            Name = name,
            BuildingNumber = name.EndsWith('B') ? "2" : "1",
            AdminWhatsapp = "+201000000001"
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
