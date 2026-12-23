using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the super admin dashboard: the view result and the building summaries
/// (ordering plus apartment and floor counts) loaded from the database.
/// </summary>
public sealed class SuperAdminHomeControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public SuperAdminHomeControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("super-admin-home-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task Index_ReturnsAViewResult()
    {
        var result = await CreateController().Index();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Index_WithNoBuildings_ReturnsAnEmptyList()
    {
        var view = Assert.IsType<ViewResult>(await CreateController().Index());

        var model = Assert.IsType<List<Building>>(view.Model);
        Assert.Empty(model);
    }

    [Fact]
    public async Task Index_ReturnsTheBuildingsOrderedByNumber()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.AddRange(
                new BuildingEntity { Id = "b2", BuildingNumber = "BLD-002", Name = "Second" },
                new BuildingEntity { Id = "b1", BuildingNumber = "BLD-001", Name = "First" });
            await db.SaveChangesAsync();
        }

        var view = Assert.IsType<ViewResult>(await CreateController().Index());

        var model = Assert.IsType<List<Building>>(view.Model);
        Assert.Equal(new[] { "BLD-001", "BLD-002" }, model.Select(building => building.BuildingNumber));
        Assert.Equal(new[] { "First", "Second" }, model.Select(building => building.Name));
    }

    [Fact]
    public async Task Index_IncludesTheApartmentAndFloorCounts()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", BuildingNumber = "BLD-001", Name = "Tower" });
            db.Floors.Add(new FloorEntity { BuildingId = "b1", Id = "f1", Label = "Ground", SortOrder = 0 });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "b1", Id = "a1", FloorId = "f1", Number = 1 });
            await db.SaveChangesAsync();
        }

        var view = Assert.IsType<ViewResult>(await CreateController().Index());

        var model = Assert.IsType<List<Building>>(view.Model);
        var building = Assert.Single(model);
        Assert.Equal(1, building.FloorsCount);
        Assert.Equal(1, building.ApartmentsCount);
    }

    private SuperAdminHomeController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        return new SuperAdminHomeController(buildings);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
