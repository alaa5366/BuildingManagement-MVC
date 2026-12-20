using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public class ApartmentWelcomeServiceTests
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("apt-welcome-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static ApartmentWelcomeService CreateService(DbContextOptions<AppDbContext> options)
    {
        var factory = new TestContextFactory(options);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

        return new ApartmentWelcomeService(
            new TargetQrService(factory),
            new QrSecurityService(factory, configuration, NullLogger<QrSecurityService>.Instance),
            new QrGeneratorService(),
            new TargetWhatsAppService(factory));
    }

    private static async Task SeedApartmentAsync(
        DbContextOptions<AppDbContext> options, string phone = "01000000001")
    {
        await using var db = new AppDbContext(options);
        db.Buildings.Add(new BuildingEntity { Id = "B1", BuildingNumber = "BLD-1", Name = "Tower" });
        db.Floors.Add(new FloorEntity { BuildingId = "B1", Id = "F1", Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = "B1",
            Id = "A1",
            FloorId = "F1",
            Number = 3,
            Phone = phone,
            Owner = "Owner"
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task GenerateAsync_UnknownApartment_ReturnsNotFound()
    {
        var options = CreateOptions();

        var result = await CreateService(options).GenerateAsync("B1", "missing", 24, "http://localhost");

        Assert.Equal(ApartmentWelcomeOutcome.NotFound, result.Outcome);
    }

    [Fact]
    public async Task GenerateAsync_ValidityAboveMaximum_ReturnsValidityTooLong()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);

        var result = await CreateService(options).GenerateAsync("B1", "A1", 100, "http://localhost");

        Assert.Equal(ApartmentWelcomeOutcome.ValidityTooLong, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task GenerateAsync_InvalidApartmentPhone_ReturnsGenerationFailed()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options, phone: "123");

        var result = await CreateService(options).GenerateAsync("B1", "A1", 24, "http://localhost");

        Assert.Equal(ApartmentWelcomeOutcome.GenerationFailed, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task GenerateAsync_ValidApartment_BuildsTheWelcomeDraft()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);

        var result = await CreateService(options).GenerateAsync("B1", "A1", 24, "http://localhost:8080");

        Assert.Equal(ApartmentWelcomeOutcome.Generated, result.Outcome);
        Assert.NotNull(result.View);
        Assert.StartsWith("http://localhost:8080", result.View!.QuickUrl);
        Assert.Contains("/Account/QuickLogin?token=", result.View.QuickUrl);
        Assert.False(string.IsNullOrWhiteSpace(result.View.MessageText));
        Assert.False(string.IsNullOrWhiteSpace(result.View.WhatsAppLink));
        Assert.False(string.IsNullOrEmpty(result.View.QrBase64));
        Assert.Equal(24, result.View.ValidityHours);
        Assert.Equal("Tower", result.View.BuildingName);
        Assert.Equal(3, result.View.ApartmentNumber);
    }

    [Fact]
    public async Task GenerateAsync_ZeroValidity_DefaultsTo24Hours()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);

        var result = await CreateService(options).GenerateAsync("B1", "A1", 0, "http://localhost");

        Assert.Equal(ApartmentWelcomeOutcome.Generated, result.Outcome);
        Assert.Equal(24, result.View!.ValidityHours);
    }
}
