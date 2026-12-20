using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public class ApartmentRecoveryServiceTests
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private readonly Mock<IAuditLogger> _audit = new();

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("apt-recovery-" + Guid.NewGuid().ToString("N"))
            .Options;

    private ApartmentRecoveryService CreateService(DbContextOptions<AppDbContext> options)
    {
        var factory = new TestContextFactory(options);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

        return new ApartmentRecoveryService(
            new TargetQrService(factory),
            new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance),
            new QrSecurityService(factory, configuration, NullLogger<QrSecurityService>.Instance),
            new QrGeneratorService(),
            _audit.Object);
    }

    private static async Task SeedApartmentAsync(
        DbContextOptions<AppDbContext> options, string apartmentId = "A1", string phone = "01000000001", int number = 3)
    {
        await using var db = new AppDbContext(options);
        if (!await db.Buildings.AnyAsync(b => b.Id == "B1"))
            db.Buildings.Add(new BuildingEntity { Id = "B1", BuildingNumber = "BLD-1", Name = "Tower" });
        if (!await db.Floors.AnyAsync(floor => floor.BuildingId == "B1" && floor.Id == "F1"))
            db.Floors.Add(new FloorEntity { BuildingId = "B1", Id = "F1", Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = "B1",
            Id = apartmentId,
            FloorId = "F1",
            Number = number,
            Phone = phone,
            Owner = "Owner"
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedPrimaryResidentAsync(
        DbContextOptions<AppDbContext> options, string phone, Guid personId, Guid accountId)
    {
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Primary Resident",
            PrimaryPhone = phone,
            IsArchived = false,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId,
            PersonId = personId,
            AccountStatus = 1,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = "B1",
            ApartmentId = "A1",
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = true,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            RecordedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task IssueAsync_UnknownApartment_ReturnsNotFound()
    {
        var options = CreateOptions();

        var result = await CreateService(options).IssueAsync("B1", "missing", "http://localhost", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.NotFound, result.Outcome);
        _audit.Verify(a => a.LogAsync(
            It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task IssueAsync_MissingPhone_ReturnsMissingPhone()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options, phone: "");

        var result = await CreateService(options).IssueAsync("B1", "A1", "http://localhost", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.MissingPhone, result.Outcome);
        Assert.False(string.IsNullOrWhiteSpace(result.ErrorMessage));
    }

    [Fact]
    public async Task IssueAsync_DuplicatePhone_ReturnsDuplicatePhone()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options, "A1", "01000000001", 1);
        await SeedApartmentAsync(options, "A2", "01000000001", 2);

        var result = await CreateService(options).IssueAsync("B1", "A1", "http://localhost", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.DuplicatePhone, result.Outcome);
    }

    [Fact]
    public async Task IssueAsync_PhoneWithoutMatchingPrimaryResident_ReturnsPhoneMismatch()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);

        var result = await CreateService(options).IssueAsync("B1", "A1", "http://localhost", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.PhoneMismatch, result.Outcome);
    }

    [Fact]
    public async Task IssueAsync_ValidPrimaryPhone_IssuesRecoveryToken()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);
        await SeedPrimaryResidentAsync(options, "01000000001", Guid.NewGuid(), Guid.NewGuid());

        var result = await CreateService(options).IssueAsync(
            "B1", "A1", "http://localhost:8080", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.Issued, result.Outcome);
        Assert.NotNull(result.View);
        Assert.Contains("/Account/QuickLogin?token=", result.View!.QuickUrl);
        Assert.StartsWith("http://localhost:8080", result.View.QuickUrl);
        Assert.False(string.IsNullOrEmpty(result.View.QrBase64));
        Assert.False(string.IsNullOrEmpty(result.View.WhatsAppLink));
        _audit.Verify(a => a.LogAsync(
            "resident.recovery_qr_issued", "B1", "A1", "admin-1", "admin",
            It.IsAny<object?>(), "warning"), Times.Once);
    }

    [Fact]
    public async Task CancelAsync_WithoutActiveToken_ReturnsNoActiveToken()
    {
        var options = CreateOptions();
        await SeedApartmentAsync(options);

        var result = await CreateService(options).CancelAsync("B1", "A1", "admin-1");

        Assert.Equal(ApartmentRecoveryOutcome.NoActiveToken, result.Outcome);
    }
}
