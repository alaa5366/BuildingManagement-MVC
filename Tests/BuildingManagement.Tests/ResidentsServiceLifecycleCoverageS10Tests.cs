using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the resident lifecycle operations of <see cref="ResidentsService"/>:
/// occupancy deletion with assignment revocation, account deactivation rules and the
/// effective occupancy counter.
/// </summary>
public sealed class ResidentsServiceLifecycleCoverageS10Tests
{
    [Fact]
    public async Task DeleteAsync_IgnoresMalformedIdAndUnknownOccupancy()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await context.Service.DeleteAsync("not-a-guid", "system");
        await context.Service.DeleteAsync(Guid.NewGuid().ToString("D"), "system");

        await using var db = context.CreateDb();
        Assert.Empty(await db.AuditEvents.ToListAsync());
        Assert.Empty(await db.ApartmentOccupancies.ToListAsync());
    }

    [Fact]
    public async Task DeleteAsync_WithoutAccount_ClosesOccupancyAndTracksAuditWithoutActor()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var occupancyId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = occupancyId, BuildingId = "b1", ApartmentId = "a1",
                PersonId = Guid.NewGuid(), ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                RecordedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await seed.SaveChangesAsync();
        }

        await context.Service.DeleteAsync(occupancyId.ToString("D"), "system");

        await using var db = context.CreateDb();
        Assert.NotNull((await db.ApartmentOccupancies.SingleAsync()).ValidToUtc);
        var audit = await db.AuditEvents.SingleAsync();
        Assert.Equal("resident.occupancy.remove", audit.EventType);
        Assert.Equal("ResidentManagement", audit.EventCategory);
        Assert.Equal("a1", audit.ResourceReference);
        Assert.Null(audit.ActorAccountId);
        Assert.Equal("system", audit.ActorReference);
    }

    [Fact]
    public async Task DeleteAsync_WithNonGuidActor_FallsBackToAccountAndDisablesOrphanedAccount()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        Guid accountId;
        await using (var db = context.CreateDb())
        {
            occupancyId = (await db.ApartmentOccupancies.SingleAsync()).OccupancyId;
            accountId = (await db.UserAccounts.SingleAsync()).AccountId;
        }

        await context.Service.DeleteAsync(occupancyId.ToString("D"), "system");

        await using var verify = context.CreateDb();
        var assignment = await verify.UserRoleAssignments.SingleAsync();
        Assert.NotNull(assignment.RevokedAtUtc);
        Assert.Equal<Guid?>(accountId, assignment.RevokedByAccountId);
        Assert.Equal("Resident occupancy removed", assignment.RevocationReason);
        Assert.Equal((byte)3, (await verify.UserAccounts.SingleAsync()).AccountStatus);
    }

    [Fact]
    public async Task DeleteAsync_WithGuidActor_RecordsThatActorAsRevoker()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        var actor = Guid.NewGuid();
        Guid occupancyId;
        await using (var db = context.CreateDb())
            occupancyId = (await db.ApartmentOccupancies.SingleAsync()).OccupancyId;

        await context.Service.DeleteAsync(occupancyId.ToString("D"), actor.ToString("D"));

        await using var verify = context.CreateDb();
        Assert.Equal<Guid?>(actor, (await verify.UserRoleAssignments.SingleAsync()).RevokedByAccountId);
    }

    [Fact]
    public async Task DeleteAsync_KeepsAccountUsable_WhenAnotherActiveRoleRemains()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        await using (var seed = context.CreateDb())
        {
            var account = await seed.UserAccounts.SingleAsync();
            account.AccountStatus = 1;
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "building-admin",
                ScopeType = 1, ScopeBuildingId = "b1", ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            occupancyId = (await seed.ApartmentOccupancies.SingleAsync()).OccupancyId;
            await seed.SaveChangesAsync();
        }

        await context.Service.DeleteAsync(occupancyId.ToString("D"), "system");

        await using var verify = context.CreateDb();
        Assert.Equal((byte)1, (await verify.UserAccounts.SingleAsync()).AccountStatus);
        Assert.Single(await verify.UserRoleAssignments.Where(item => item.RevokedAtUtc == null).ToListAsync());
    }

    [Fact]
    public async Task DeleteAsync_DisablesAccount_WhenTheOnlyOtherRoleStartsInTheFuture()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        await using (var seed = context.CreateDb())
        {
            var account = await seed.UserAccounts.SingleAsync();
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "building-admin",
                ScopeType = 1, ScopeBuildingId = "b1", ValidFromUtc = DateTime.UtcNow.AddDays(1),
                GrantedAtUtc = DateTime.UtcNow.AddDays(1)
            });
            occupancyId = (await seed.ApartmentOccupancies.SingleAsync()).OccupancyId;
            await seed.SaveChangesAsync();
        }

        await context.Service.DeleteAsync(occupancyId.ToString("D"), "system");

        await using var verify = context.CreateDb();
        Assert.Equal((byte)3, (await verify.UserAccounts.SingleAsync()).AccountStatus);
    }

    [Fact]
    public async Task CountAsync_CountsOnlyCurrentlyEffectiveOccupancies()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Counter Person" });
            seed.ApartmentOccupancies.AddRange(
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a1",
                    PersonId = personId, ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now
                },
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a2",
                    PersonId = personId, ValidFromUtc = now.AddDays(-5), ValidToUtc = now.AddDays(-1),
                    RecordedAtUtc = now.AddDays(-5)
                },
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a3",
                    PersonId = personId, ValidFromUtc = now.AddDays(1), RecordedAtUtc = now
                });
            await seed.SaveChangesAsync();
        }

        Assert.Equal(1, await context.Service.CountAsync());
    }
}
