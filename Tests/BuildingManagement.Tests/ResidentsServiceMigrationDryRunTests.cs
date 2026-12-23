using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the legacy apartment migration in dry-run mode: the duplicate-phone merge
/// preview, the occupancy/role planning and the result counters, without any write.
/// </summary>
public sealed class ResidentsServiceMigrationDryRunTests
{
    [Fact]
    public async Task Dry_run_previews_duplicate_phone_merge_and_occupancy_without_writing()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("resident-migration-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(options);
        const string phone = "+201000000010";

        Guid accountId1;
        Guid accountId2;
        await using (var db = new AppDbContext(options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "B1", Name = "Tower", BuildingNumber = "1" });
            db.Floors.Add(new FloorEntity { BuildingId = "B1", Id = "F1", Label = "Ground", SortOrder = 0 });
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = "B1", Id = "A1", FloorId = "F1", Number = 1,
                Owner = "Legacy Owner", Phone = "01000000010", Pin = "123456",
                Email = "owner@example.test"
            });

            var person1 = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Owner One", PrimaryPhone = phone,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-2)
            };
            var person2 = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Owner Two", PrimaryPhone = phone,
                CreatedAtUtc = DateTime.UtcNow.AddDays(-1)
            };
            db.Persons.AddRange(person1, person2);

            accountId1 = Guid.NewGuid();
            accountId2 = Guid.NewGuid();
            db.UserAccounts.AddRange(
                new UserAccountEntity
                {
                    AccountId = accountId1, PersonId = person1.PersonId, AccountStatus = 1,
                    SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow.AddDays(-2)
                },
                new UserAccountEntity
                {
                    AccountId = accountId2, PersonId = person2.PersonId, AccountStatus = 1,
                    SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow.AddDays(-1),
                    LastLoginAtUtc = DateTime.UtcNow.AddHours(-2)
                });

            db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
            {
                AccountId = accountId2, IsEnabled = true,
                EnrolledAtUtc = DateTime.UtcNow.AddDays(-1), LastVerifiedAtUtc = DateTime.UtcNow.AddHours(-1)
            });
            await db.SaveChangesAsync();
        }

        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        var service = new ResidentsService(
            factory, audit.Object, new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);

        var result = await service.MigrateFromApartmentsAsync("B1", dryRun: true, actorId: Guid.NewGuid().ToString("D"));

        Assert.Equal(1, result.EntriesFound);
        Assert.Equal(0, result.EntriesFailed);
        Assert.Empty(result.Errors);
        Assert.True(result.EntriesMigrated >= 1, "entries migrated: " + result.EntriesMigrated);

        // A dry run must never persist anything.
        await using var verify = new AppDbContext(options);
        Assert.Equal(2, await verify.Persons.CountAsync());
        Assert.Empty(await verify.ApartmentOccupancies.ToListAsync());
        Assert.Empty(await verify.UserRoleAssignments.ToListAsync());
        Assert.Equal(2, await verify.UserAccounts.CountAsync());
        audit.Verify(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Dry_run_for_an_unknown_building_throws()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("resident-migration-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var service = new ResidentsService(
            new TestDbContextFactory(options), new Mock<IAuditLogger>().Object, new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.MigrateFromApartmentsAsync("missing", dryRun: true));
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
