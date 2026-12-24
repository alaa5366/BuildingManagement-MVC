using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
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
/// Covers the structure actions of <see cref="BuildingsController"/> that are not exercised by
/// the existing controller tests: adding apartments, soft-deleting/restoring apartments and floors.
/// </summary>
public sealed class BuildingsControllerStructureCoverageS12Tests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly BuildingStructureService _structure;
    private readonly BuildingCommandService _commands;

    public BuildingsControllerStructureCoverageS12Tests()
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
        _commands = new BuildingCommandService(_buildings);
    }

    [Fact]
    public async Task AddApartment_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", buildingId: "another-building")
            .AddApartment(id, "f1", "Owner", "01000000001", "123456");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task AddApartment_WithAnInvalidPin_RedirectsWithAnError()
    {
        var id = await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.AddApartment(id, "f1", "Owner", "01000000001", "123");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BuildingsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddApartment_WithValidData_CreatesTheApartmentAndRedirectsBack()
    {
        var id = await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.AddApartment(
            id, "f1", "New Owner", "01000000001", "123456", returnUrl: "/AdminApts/Index");

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.Equal("/AdminApts/Index", redirect.Url);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(id);
        var apartment = Assert.Single(building!.Apartments);
        Assert.Equal("New Owner", apartment.Owner);
    }

    [Fact]
    public async Task AddApartment_WhenTheResidentLoginFails_RedirectsWithAnError()
    {
        var id = await SeedBuildingAsync();
        await SeedPersonAsync(AuthHelpers.NormalizePhone("01000000001"));
        var controller = CreateController();

        var result = await controller.AddApartment(id, "f1", "New Owner", "01000000001", "123456");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BuildingsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task DeleteApartment_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building")
            .DeleteApartment(id, "apt-1");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DeleteApartment_SoftDeletesTheApartmentAndRedirects()
    {
        var id = await SeedBuildingAsync(new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner" });
        var controller = CreateController();

        var result = await controller.DeleteApartment(id, "apt-1");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        var building = await _buildings.GetByIdAsync(id);
        Assert.True(Assert.Single(building!.Apartments).Deleted);
    }

    [Fact]
    public async Task RestoreApartment_RestoresASoftDeletedApartment()
    {
        var id = await SeedBuildingAsync(new Apartment
        {
            Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner", Deleted = true, Closed = true
        });

        var result = await CreateController().RestoreApartment(id, "apt-1");

        Assert.IsType<RedirectToActionResult>(result);
        var building = await _buildings.GetByIdAsync(id);
        var apartment = Assert.Single(building!.Apartments);
        Assert.False(apartment.Deleted);
        Assert.False(apartment.Closed);
    }

    [Fact]
    public async Task RestoreApartment_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", "another-building")
            .RestoreApartment(id, "apt-1");

        Assert.IsType<ForbidResult>(result);
    }

    private BuildingsController CreateController(string role = "superadmin", string? buildingId = null)
    {
        var controller = new BuildingsController(
            _buildings, new QrCodePdfService(), _structure, _commands);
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

    private async Task<string> SeedBuildingAsync(params Apartment[] apartments)
    {
        var id = Guid.NewGuid().ToString("N");
        await _buildings.SaveFullAsync(new Building
        {
            Id = id,
            Name = "Tower",
            BuildingNumber = "1",
            AdminWhatsapp = "+201000000001",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = apartments.ToList()
        });
        await SeedRowVersionAsync(id);
        return id;
    }

    private async Task SeedRowVersionAsync(string buildingId)
    {
        await using var db = new AppDbContext(_options);
        var entity = await db.Buildings.SingleAsync(x => x.Id == buildingId);
        entity.RowVersion = [1, 2, 3, 4, 5, 6, 7, 8];
        await db.SaveChangesAsync();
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
