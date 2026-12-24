using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mutation paths of <see cref="ResidentsService"/>: profile updates, access
/// enable/disable, apartment-wide access toggling and apartment moves.
/// </summary>
public sealed class ResidentsServiceUpdatesCoverageS10Tests
{
    [Fact]
    public async Task UpdateAsync_MalformedOrUnknownId_IsNoOp()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await context.Service.UpdateAsync("bad", "Ali", "0100", "0100", null, true, true, "system");
        await context.Service.UpdateAsync(Guid.NewGuid().ToString("D"), "Ali", "0100", "0100", null, true, true, "system");

        await using var db = context.CreateDb();
        Assert.Empty(await db.AuditEvents.ToListAsync());
    }

    [Fact]
    public async Task UpdateAsync_ArchivedPerson_IsNoOp()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        string occupancyId;
        await using (var seed = context.CreateDb())
        {
            occupancyId = (await seed.ApartmentOccupancies.SingleAsync()).OccupancyId.ToString("D");
            var person = await seed.Persons.SingleAsync();
            person.IsArchived = true;
            await seed.SaveChangesAsync();
        }

        await context.Service.UpdateAsync(occupancyId, "Ali Updated", "0100", "0100", null, false, false, "system");

        await using var db = context.CreateDb();
        Assert.Empty(await db.AuditEvents.Where(item => item.EventType == "resident.update").ToListAsync());
        Assert.Equal("Ali", (await db.Persons.SingleAsync()).DisplayName);
    }

    [Fact]
    public async Task UpdateAsync_InvalidName_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        string occupancyId;
        await using (var db = context.CreateDb())
            occupancyId = (await db.ApartmentOccupancies.SingleAsync()).OccupancyId.ToString("D");

        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.UpdateAsync(occupancyId, " ", "0100", "0100", null, true, true, "system"));
    }

    [Fact]
    public async Task UpdateAsync_WhenPrimary_ClearsOtherPrimaryOccupancy()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "First", "01000000001", "01000000001", null, true, true, "system");
        await context.Service.CreateAsync("b1", "a1", "Second", "01000000002", "01000000002", null, true, true, "system");
        Guid firstOccupancyId;
        await using (var seed = context.CreateDb())
        {
            var occupancies = await seed.ApartmentOccupancies.OrderBy(item => item.RecordedAtUtc).ToListAsync();
            foreach (var occupancy in occupancies) occupancy.IsPrimary = true;
            firstOccupancyId = occupancies[0].OccupancyId;
            await seed.SaveChangesAsync();
        }

        await context.Service.UpdateAsync(firstOccupancyId.ToString("D"), "First", "01000000001",
            "01000000001", null, true, false, "system");

        await using var db = context.CreateDb();
        var updated = await db.ApartmentOccupancies.SingleAsync(item => item.OccupancyId == firstOccupancyId);
        Assert.True(updated.IsPrimary);
        Assert.Equal((byte)2, updated.OccupancyType);
        Assert.Single(await db.ApartmentOccupancies.Where(item => item.IsPrimary).ToListAsync());
    }

    [Fact]
    public async Task SetDisabledAsync_MalformedUnknownOrAccountlessOccupancy_IsNoOp()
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

        await context.Service.SetDisabledAsync("bad", true, null, "system");
        await context.Service.SetDisabledAsync(Guid.NewGuid().ToString("D"), true, null, "system");
        await context.Service.SetDisabledAsync(occupancyId.ToString("D"), true, null, "system");

        await using var db = context.CreateDb();
        Assert.Empty(await db.AuditEvents.ToListAsync());
    }

    [Fact]
    public async Task SetDisabledAsync_UsesDefaultAndCustomRevocationReasons()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "First", "01000000001", "01000000001", null, true, true, "system");
        await context.Service.CreateAsync("b1", "a1", "Second", "01000000002", "01000000002", null, true, true, "system");
        var residents = await context.Service.GetByApartmentAsync("b1", "a1");
        var actor = Guid.NewGuid();

        await context.Service.SetDisabledAsync(residents.Single(item => item.Name == "First").Id, true, null, actor.ToString("D"));
        await context.Service.SetDisabledAsync(residents.Single(item => item.Name == "Second").Id, true, "  Review  ", "system");

        await using var db = context.CreateDb();
        var assignments = await db.UserRoleAssignments.Where(item => item.RevokedAtUtc != null).ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.Contains(assignments, item => item.RevocationReason == "Resident access disabled");
        Assert.Contains(assignments, item => item.RevocationReason == "Review");
        Assert.Contains(assignments, item => item.RevokedByAccountId == actor);
    }

    [Fact]
    public async Task SetDisabledAsync_Reenable_CreatesAssignmentOnlyOnce()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        var resident = (await context.Service.GetByApartmentAsync("b1", "a1")).Single();

        await context.Service.SetDisabledAsync(resident.Id, true, "pause", "system");
        await context.Service.SetDisabledAsync(resident.Id, false, null, "system");
        await context.Service.SetDisabledAsync(resident.Id, false, null, "system");

        await using var db = context.CreateDb();
        var assignments = await db.UserRoleAssignments.ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.Single(assignments.Where(item => item.RevokedAtUtc == null).ToList());
    }

    [Fact]
    public async Task SetApartmentAccessAsync_DisablesAndRestoresEveryOccupant()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "First", "01000000001", "01000000001", null, true, true, "system");
        await context.Service.CreateAsync("b1", "a1", "Second", "01000000002", "01000000002", null, true, true, "system");

        await context.Service.SetApartmentAccessAsync("b1", "a1", true, "floor deleted", "system");
        await using (var check = context.CreateDb())
            Assert.Equal(2, await check.UserRoleAssignments.CountAsync(item => item.RevokedAtUtc != null));

        await context.Service.SetApartmentAccessAsync("b1", "a1", false, null, "system");

        await using var db = context.CreateDb();
        Assert.Equal(2, await db.UserRoleAssignments.CountAsync(item => item.RevokedAtUtc == null));
        Assert.Equal(4, await db.UserRoleAssignments.CountAsync());
    }
}
