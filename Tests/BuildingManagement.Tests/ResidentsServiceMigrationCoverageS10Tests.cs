using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the planning and validation branches of the legacy apartment migration in
/// <see cref="ResidentsService"/>: role validation, ambiguous occupancies, missing links,
/// name-based identity reuse and building scoping.
/// </summary>
public sealed class ResidentsServiceMigrationCoverageS10Tests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public async Task Migrate_UnknownBuilding_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MigrateFromApartmentsAsync("missing", dryRun: true));

        Assert.Equal("migration-building-not-found", error.Message);
    }

    [Fact]
    public async Task Migrate_WithInactiveResidentRole_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            seed.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = false
            });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MigrateFromApartmentsAsync("b1", dryRun: true));
        Assert.Equal("resident-role-inactive", error.Message);
    }

    [Fact]
    public async Task Migrate_MultipleActiveOccupancies_AreReportedAndSkipped()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000001");
        await context.SeedApartmentAsync("b1", "a2", owner: "", phone: "");
        await using (var seed = context.CreateDb())
        {
            var first = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "First" };
            var second = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Second" };
            seed.Persons.AddRange(first, second);
            seed.ApartmentOccupancies.AddRange(
                Occupancy("a1", first.PersonId), Occupancy("a1", second.PersonId));
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Equal(1, result.EntriesFound);
        Assert.Equal(1, result.EntriesFailed);
        Assert.Contains(result.Errors, item => item.Contains("multiple active occupancy records require review"));
    }

    [Fact]
    public async Task Migrate_LinkedPersonMissing_IsReported()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            seed.ApartmentOccupancies.Add(Occupancy("a1", Guid.NewGuid()));
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Equal(1, result.EntriesFailed);
        Assert.Contains(result.Errors, item => item.Contains("linked person record is unavailable"));
    }

    [Fact]
    public async Task Migrate_UniqueOwnerNameWithoutPhone_ReusesPersonAndBackfillsEmail()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(owner: "Sara Ali", phone: "");
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "sara ali", CreatedAtUtc = Now });
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(1, result.EntriesMigrated);
        await using var db = context.CreateDb();
        Assert.Single(await db.Persons.ToListAsync());
        Assert.Equal(personId, (await db.ApartmentOccupancies.SingleAsync()).PersonId);
        Assert.Equal("owner@example.test", (await db.Persons.SingleAsync()).PrimaryEmail);
        Assert.Equal("OWNER@EXAMPLE.TEST", (await db.UserAccounts.SingleAsync()).NormalizedEmail);
    }

    [Fact]
    public async Task Migrate_NonUniqueOwnerNameWithoutPhone_IsReported()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(owner: "Same Name", phone: "");
        await using (var seed = context.CreateDb())
        {
            seed.Persons.AddRange(
                new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "same name" },
                new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "SAME NAME" });
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Equal(1, result.EntriesFailed);
        Assert.Contains(result.Errors, item => item.Contains("owner name is not unique and phone is missing"));
    }

    [Fact]
    public async Task Migrate_SecondRun_SkipsCompletedEntries()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);
        var repeated = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(0, repeated.EntriesMigrated);
        Assert.Equal(1, repeated.EntriesSkipped);
    }

    [Fact]
    public async Task Migrate_BuildingFilter_ScopesTheScan()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "One", phone: "01000000021");
        await context.SeedApartmentAsync("b2", "a2", owner: "Two", phone: "01000000022");

        var scoped = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);
        var all = await context.Service.MigrateFromApartmentsAsync(null, dryRun: true);

        Assert.Equal(1, scoped.EntriesFound);
        Assert.Equal(1, scoped.BuildingsScanned);
        Assert.Equal(2, all.EntriesFound);
        Assert.Equal(2, all.BuildingsScanned);
    }

    [Fact]
    public async Task Migrate_WithoutOwnerRows_ScansNothing()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(owner: "", phone: "");

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Equal(0, result.EntriesFound);
        Assert.Contains("Apartments scanned: 0", result.Details);
    }

    private static ApartmentOccupancyEntity Occupancy(string apartmentId, Guid personId) => new()
    {
        OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = apartmentId,
        PersonId = personId, ValidFromUtc = Now.AddDays(-2), RecordedAtUtc = Now.AddDays(-2)
    };
}
