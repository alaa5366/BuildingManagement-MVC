using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the floor-related actions of <see cref="BuildingsController"/>: adding a floor whose
/// resident login fails, and soft-deleting/restoring floors with their apartments.
/// </summary>
public sealed class BuildingsControllerFloorCoverageS12Tests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly BuildingStructureService _structure;

    public BuildingsControllerFloorCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var residents = new ResidentsService(
            factory, new Mock<IAuditLogger>().Object, new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);
        _structure = new BuildingStructureService(
            _buildings, residents, NullLogger<BuildingStructureService>.Instance);
    }

    [Fact]
    public async Task AddFloor_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building")
            .AddFloor(id, "Second", "Owner", "01000000001", "123456");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task AddFloor_WhenTheResidentLoginFails_RedirectsWithAnError()
    {
        var id = await SeedBuildingAsync();
        await SeedPersonAsync(AuthHelpers.NormalizePhone("01000000001"));
        var controller = CreateController();

        var result = await controller.AddFloor(id, "Second", "New Owner", "01000000001", "123456");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BuildingsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task DeleteFloor_ForAMissingBuilding_ReturnsNotFound()
    {
        var result = await CreateController().DeleteFloor("missing", "f1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task DeleteFloor_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building").DeleteFloor(id, "f1");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DeleteFloor_SoftDeletesTheFloorAndItsApartments()
    {
        var id = await SeedBuildingAsync(
            new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner" });

        var result = await CreateController().DeleteFloor(id, "f1");

        Assert.IsType<RedirectToActionResult>(result);
        var building = await _buildings.GetByIdAsync(id);
        Assert.True(Assert.Single(building!.Floors).Deleted);
        Assert.True(Assert.Single(building.Apartments).Deleted);
    }

    [Fact]
    public async Task RestoreFloor_ForAMissingBuilding_ReturnsNotFound()
    {
        var result = await CreateController().RestoreFloor("missing", "f1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task RestoreFloor_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building").RestoreFloor(id, "f1");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task RestoreFloor_RestoresTheFloorAndItsApartments()
    {
        var id = await SeedBuildingAsync();
        await using (var db = new AppDbContext(_options))
        {
            db.Floors.Add(new FloorEntity
            {
                BuildingId = id, Id = "f2", Label = "First", SortOrder = 1, IsDeleted = true
            });
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = id, Id = "apt-2", FloorId = "f2", Number = 2,
                Owner = "Owner", IsDeleted = true, IsClosed = true
            });
            await db.SaveChangesAsync();
        }

        var result = await CreateController().RestoreFloor(id, "f2");

        Assert.IsType<RedirectToActionResult>(result);
        var building = await _buildings.GetByIdAsync(id);
        Assert.False(building!.Floors.Single(floor => floor.Id == "f2").Deleted);
        Assert.False(building.Apartments.Single(apt => apt.Id == "apt-2").Deleted);
    }

    private BuildingsController CreateController(string role = "superadmin", string? buildingId = null)
    {
        var controller = new BuildingsController(
            _buildings, new QrCodePdfService(), _structure, new BuildingCommandService(_buildings));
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

    private async Task<string> SeedBuildingAsync(params Apartment[] apartments)
    {
        var id = Guid.NewGuid().ToString("N");
        await _buildings.SaveFullAsync(new Building
        {
            Id = id,
            Name = "Tower",
            BuildingNumber = "1",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = apartments.ToList()
        });
        await using var db = new AppDbContext(_options);
        var entity = await db.Buildings.SingleAsync(x => x.Id == id);
        entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        await db.SaveChangesAsync();
        return id;
    }

    private async Task SeedPersonAsync(string phone)
    {
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = Guid.NewGuid(),
            DisplayName = "Existing Person",
            PrimaryPhone = phone,
            CreatedAtUtc = DateTime.UtcNow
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
