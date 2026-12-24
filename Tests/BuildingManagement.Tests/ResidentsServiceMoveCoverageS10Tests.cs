using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="ResidentsService.MoveAsync"/>: argument and state validation, reuse of an
/// existing target occupancy and scope, and primary-occupancy transfer.
/// </summary>
public sealed class ResidentsServiceMoveCoverageS10Tests
{
    [Fact]
    public async Task MoveAsync_InvalidArguments_Throw()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.MoveAsync("bad", "a1", "system"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.MoveAsync(Guid.NewGuid().ToString("D"), " ", "system"));
    }

    [Fact]
    public async Task MoveAsync_UnknownOrExpiredOccupancy_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.SeedApartmentAsync("b1", "a2");
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        await using (var seed = context.CreateDb())
            occupancyId = (await seed.ApartmentOccupancies.SingleAsync()).OccupancyId;

        var unknown = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MoveAsync(Guid.NewGuid().ToString("D"), "a2", "system"));
        Assert.Equal("resident-occupancy-not-found", unknown.Message);

        await using (var seed = context.CreateDb())
        {
            (await seed.ApartmentOccupancies.SingleAsync()).ValidToUtc = DateTime.UtcNow.AddDays(-1);
            await seed.SaveChangesAsync();
        }

        var expired = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MoveAsync(occupancyId.ToString("D"), "a2", "system"));
        Assert.Equal("resident-occupancy-not-active", expired.Message);
    }

    [Fact]
    public async Task MoveAsync_ToSameApartment_ReturnsCurrentOccupancy()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        await using (var db = context.CreateDb())
            occupancyId = (await db.ApartmentOccupancies.SingleAsync()).OccupancyId;

        var repeated = await context.Service.MoveAsync(occupancyId.ToString("D"), "a1", "system");

        Assert.Equal(occupancyId, repeated);
        await using var verify = context.CreateDb();
        Assert.Single(await verify.ApartmentOccupancies.ToListAsync());
    }

    [Fact]
    public async Task MoveAsync_MissingTargetApartment_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid occupancyId;
        await using (var db = context.CreateDb())
            occupancyId = (await db.ApartmentOccupancies.SingleAsync()).OccupancyId;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MoveAsync(occupancyId.ToString("D"), "missing", "system"));
        Assert.Equal("target-apartment-not-found", error.Message);
    }

    [Fact]
    public async Task MoveAsync_ReusesExistingTargetOccupancyAndScope()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b1", "a2");
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid personId;
        await using (var db = context.CreateDb())
            personId = (await db.Persons.SingleAsync()).PersonId;
        await context.Service.CreateAsync("b1", "a2", "Ali", "01001234567", "01001234567", null, true, true,
            "system", personId);
        Guid sourceOccupancyId;
        Guid targetOccupancyId;
        await using (var db = context.CreateDb())
        {
            sourceOccupancyId = (await db.ApartmentOccupancies.SingleAsync(item => item.ApartmentId == "a1")).OccupancyId;
            targetOccupancyId = (await db.ApartmentOccupancies.SingleAsync(item => item.ApartmentId == "a2")).OccupancyId;
        }

        var movedTo = await context.Service.MoveAsync(sourceOccupancyId.ToString("D"), "a2", "system");

        Assert.Equal(targetOccupancyId, movedTo);
        await using var verify = context.CreateDb();
        Assert.Equal(2, await verify.ApartmentOccupancies.CountAsync());
        Assert.Equal(2, await verify.UserRoleAssignments.CountAsync());
    }

    [Fact]
    public async Task MoveAsync_CurrentPrimary_ClearsTargetPrimaryOccupancy()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b1", "a2");
        await context.Service.CreateAsync("b1", "a1", "Mover", "01000000001", "01000000001", null, true, true, "system");
        await context.Service.CreateAsync("b1", "a2", "Stayer", "01000000002", "01000000002", null, true, true, "system");
        Guid sourceOccupancyId;
        Guid stayerOccupancyId;
        await using (var db = context.CreateDb())
        {
            sourceOccupancyId = (await db.ApartmentOccupancies.SingleAsync(item => item.ApartmentId == "a1")).OccupancyId;
            stayerOccupancyId = (await db.ApartmentOccupancies.SingleAsync(item => item.ApartmentId == "a2")).OccupancyId;
        }

        var movedTo = await context.Service.MoveAsync(sourceOccupancyId.ToString("D"), "a2", "system");

        await using var verify = context.CreateDb();
        Assert.False((await verify.ApartmentOccupancies.SingleAsync(item => item.OccupancyId == stayerOccupancyId)).IsPrimary);
        Assert.True((await verify.ApartmentOccupancies.SingleAsync(item => item.OccupancyId == movedTo)).IsPrimary);
    }
}
