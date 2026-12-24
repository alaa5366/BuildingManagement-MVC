using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the WhatsApp administration page and saved-template persistence paths of
/// <see cref="TargetWhatsAppService"/>: <c>GetIndexAsync</c>, <c>SaveTemplateAsync</c> and
/// <c>DeleteTemplateAsync</c>.
/// </summary>
public sealed class TargetWhatsAppServiceTemplatesCoverageS22
{
    private const string BuildingId = "building-1";

    [Fact]
    public async Task GetIndexAsync_UnknownBuilding_ReturnsNull()
    {
        var service = CreateService(CreateOptions());

        Assert.Null(await service.GetIndexAsync(BuildingId));
    }

    [Fact]
    public async Task GetIndexAsync_ReturnsActiveApartmentsAndTemplatesInOrder()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var service = CreateService(options);

        var model = Assert.IsType<WhatsAppIndexViewModel>(await service.GetIndexAsync(BuildingId));

        Assert.Equal("Tower", model.BuildingName);
        Assert.Equal(new[] { "apt-1", "apt-2" }, model.Apartments.Select(x => x.Id));
        Assert.Equal(new[] { 1, 2 }, model.Apartments.Select(x => x.Number));
        Assert.Equal("First", model.Apartments[0].Owner);
        Assert.Equal(new[] { "Alpha", "Beta" }, model.SavedTemplates.Select(x => x.Name));
        Assert.Equal("alpha", model.SavedTemplates[0].Message);
    }

    [Theory]
    [InlineData("a", "message")]
    [InlineData("   ", "message")]
    [InlineData("name", "m")]
    [InlineData("name", "   ")]
    public async Task SaveTemplateAsync_RejectsValuesOutsideTheAllowedLength(string name, string message)
    {
        var service = CreateService(CreateOptions());

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SaveTemplateAsync(BuildingId, name, message, createdByUid: null));
    }

    [Fact]
    public async Task SaveTemplateAsync_RejectsValuesLongerThanTheLimits()
    {
        var service = CreateService(CreateOptions());

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SaveTemplateAsync(BuildingId, new string('n', 101), "message", createdByUid: null));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.SaveTemplateAsync(BuildingId, "name", new string('m', 4001), createdByUid: null));
    }

    [Fact]
    public async Task SaveTemplateAsync_CreatesATrimmedActiveTemplate()
    {
        var options = CreateOptions();

        var id = await CreateService(options)
            .SaveTemplateAsync(BuildingId, "  Payment  ", "  Hello {owner}  ", "admin-1");

        await using var db = new AppDbContext(options);
        var entity = await db.SavedWhatsAppTemplates.SingleAsync(x => x.Id == id);
        Assert.Equal(BuildingId, entity.BuildingId);
        Assert.Equal("Payment", entity.Name);
        Assert.Equal("Hello {owner}", entity.Message);
        Assert.True(entity.IsActive);
        Assert.Equal("admin-1", entity.CreatedByUid);
    }

    [Fact]
    public async Task SaveTemplateAsync_UpdatesAnExistingTemplateInPlace()
    {
        var options = CreateOptions();
        var templateId = Guid.NewGuid();
        await using (var seed = new AppDbContext(options))
        {
            seed.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = templateId,
                BuildingId = BuildingId,
                Name = "Old",
                Message = "old",
                IsActive = false,
                CreatedByUid = "creator"
            });
            await seed.SaveChangesAsync();
        }

        var id = await CreateService(options)
            .SaveTemplateAsync(BuildingId, "New", "new body", "editor", templateId);

        Assert.Equal(templateId, id);
        await using var db = new AppDbContext(options);
        var entity = await db.SavedWhatsAppTemplates.SingleAsync();
        Assert.Equal("New", entity.Name);
        Assert.Equal("new body", entity.Message);
        Assert.True(entity.IsActive);
        Assert.Equal("creator", entity.CreatedByUid);
    }

    [Fact]
    public async Task SaveTemplateAsync_RejectsAnUnknownOrForeignTemplateUpdate()
    {
        var options = CreateOptions();
        var foreignId = Guid.NewGuid();
        await using (var seed = new AppDbContext(options))
        {
            seed.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = foreignId,
                BuildingId = "building-2",
                Name = "Foreign",
                Message = "foreign"
            });
            await seed.SaveChangesAsync();
        }

        var service = CreateService(options);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SaveTemplateAsync(BuildingId, "Name", "Body", createdByUid: null, templateId: Guid.NewGuid()));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.SaveTemplateAsync(BuildingId, "Name", "Body", createdByUid: null, templateId: foreignId));
    }

    [Fact]
    public async Task DeleteTemplateAsync_UnknownTemplate_ReturnsFalse()
    {
        var service = CreateService(CreateOptions());

        Assert.False(await service.DeleteTemplateAsync(BuildingId, Guid.NewGuid()));
    }

    [Fact]
    public async Task DeleteTemplateAsync_TemplateInAnotherBuilding_ReturnsFalse()
    {
        var options = CreateOptions();
        var templateId = Guid.NewGuid();
        await using (var seed = new AppDbContext(options))
        {
            seed.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = templateId,
                BuildingId = "building-2",
                Name = "Foreign",
                Message = "foreign"
            });
            await seed.SaveChangesAsync();
        }

        Assert.False(await CreateService(options).DeleteTemplateAsync(BuildingId, templateId));
    }

    [Fact]
    public async Task DeleteTemplateAsync_DeactivatesTheTemplate()
    {
        var options = CreateOptions();
        var templateId = Guid.NewGuid();
        await using (var seed = new AppDbContext(options))
        {
            seed.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = templateId,
                BuildingId = BuildingId,
                Name = "Keep",
                Message = "text"
            });
            await seed.SaveChangesAsync();
        }

        Assert.True(await CreateService(options).DeleteTemplateAsync(BuildingId, templateId));

        await using var db = new AppDbContext(options);
        var entity = await db.SavedWhatsAppTemplates.SingleAsync();
        Assert.False(entity.IsActive);
    }

    private static async Task SeedAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = new AppDbContext(options);
        db.Buildings.AddRange(
            new BuildingEntity { Id = BuildingId, BuildingNumber = "BLD-1", Name = "Tower" },
            new BuildingEntity { Id = "building-2", BuildingNumber = "BLD-2", Name = "Second" });
        db.Apartments.AddRange(
            Apartment("apt-2", 2, "Second"),
            Apartment("apt-1", 1, "First"),
            new ApartmentEntity { BuildingId = BuildingId, Id = "apt-closed", FloorId = "floor-1", Number = 3, IsClosed = true },
            new ApartmentEntity { BuildingId = BuildingId, Id = "apt-disabled", FloorId = "floor-1", Number = 4, IsDisabled = true },
            new ApartmentEntity { BuildingId = "building-2", Id = "apt-other", FloorId = "floor-1", Number = 5 });
        db.SavedWhatsAppTemplates.AddRange(
            Template(BuildingId, "Beta", "beta"),
            Template(BuildingId, "Alpha", "alpha"),
            new SavedWhatsAppTemplateEntity
            {
                Id = Guid.NewGuid(), BuildingId = BuildingId, Name = "Hidden", Message = "hidden", IsActive = false
            },
            Template("building-2", "Foreign", "foreign"));
        await db.SaveChangesAsync();
    }

    private static ApartmentEntity Apartment(string id, int number, string owner) => new()
    {
        BuildingId = BuildingId,
        Id = id,
        FloorId = "floor-1",
        Number = number,
        Owner = owner
    };

    private static SavedWhatsAppTemplateEntity Template(string buildingId, string name, string message) => new()
    {
        Id = Guid.NewGuid(),
        BuildingId = buildingId,
        Name = name,
        Message = message,
        IsActive = true
    };

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

    private static TargetWhatsAppService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestDbContextFactory(options));

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
