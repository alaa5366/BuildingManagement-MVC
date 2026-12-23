using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Resident lookups and listings.</summary>
public sealed partial class ResidentsService
{

    /// <summary>Lists active people already associated with a building, or all people for a SuperAdmin registration flow.</summary>
    public async Task<List<PersonEntity>> GetPeopleForRegistrationAsync(string buildingId, bool includeAllBuildings = false)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var query = db.Persons.AsNoTracking().Where(person => !person.IsArchived);
        if (!includeAllBuildings)
        {
            var personIds = db.ApartmentOccupancies.AsNoTracking()
                .Where(item => item.BuildingId == buildingId)
                .Select(item => item.PersonId).Distinct();
            query = query.Where(person => personIds.Contains(person.PersonId));
        }
        return await query.OrderBy(person => person.DisplayName).Take(500).ToListAsync();
    }

    /// <summary> Gets or previews data through GetByBuildingAsync. </summary>
    public async Task<List<ResidentEntity>> GetByBuildingAsync(string buildingId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var rows = await (
            from occupancy in db.ApartmentOccupancies.AsNoTracking()
            join person in db.Persons.AsNoTracking() on occupancy.PersonId equals person.PersonId
            join accountRow in db.UserAccounts.AsNoTracking() on person.PersonId equals accountRow.PersonId into accountRows
            from account in accountRows.DefaultIfEmpty()
            where occupancy.BuildingId == buildingId && !person.IsArchived
                && occupancy.ValidFromUtc <= now && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)
            orderby occupancy.ApartmentId, occupancy.IsPrimary descending, person.DisplayName
            select new { Occupancy = occupancy, Person = person, Account = account })
            .ToListAsync();
        var accountIds = rows.Where(row => row.Account != null).Select(row => row.Account!.AccountId).Distinct().ToList();
        var assignments = await GetResidentAssignmentsAsync(db, accountIds, now);
        return rows.Select(row => Map(row.Occupancy, row.Person, row.Account, assignments, now)).ToList();
    }

    /// <summary> Gets or previews data through GetByApartmentAsync. </summary>
    public async Task<List<ResidentEntity>> GetByApartmentAsync(string buildingId, string apartmentId)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var rows = await (
            from occupancy in db.ApartmentOccupancies.AsNoTracking()
            join person in db.Persons.AsNoTracking() on occupancy.PersonId equals person.PersonId
            join accountRow in db.UserAccounts.AsNoTracking() on person.PersonId equals accountRow.PersonId into accountRows
            from account in accountRows.DefaultIfEmpty()
            where occupancy.BuildingId == buildingId && occupancy.ApartmentId == apartmentId && !person.IsArchived
                && occupancy.ValidFromUtc <= now && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)
            orderby occupancy.IsPrimary descending, person.DisplayName
            select new { Occupancy = occupancy, Person = person, Account = account })
            .ToListAsync();
        var accountIds = rows.Where(row => row.Account != null).Select(row => row.Account!.AccountId).Distinct().ToList();
        var assignments = await GetResidentAssignmentsAsync(db, accountIds, now);
        return rows.Select(row => Map(row.Occupancy, row.Person, row.Account, assignments, now)).ToList();
    }

    /// <summary> Gets or previews data through GetByIdAsync. </summary>
    public async Task<ResidentEntity?> GetByIdAsync(string id)
    {
        if (!Guid.TryParse(id, out var occupancyId)) return null;
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var row = await (
            from occupancy in db.ApartmentOccupancies.AsNoTracking()
            join person in db.Persons.AsNoTracking() on occupancy.PersonId equals person.PersonId
            join accountRow in db.UserAccounts.AsNoTracking() on person.PersonId equals accountRow.PersonId into accountRows
            from account in accountRows.DefaultIfEmpty()
            where occupancy.OccupancyId == occupancyId && !person.IsArchived
            select new { Occupancy = occupancy, Person = person, Account = account })
            .SingleOrDefaultAsync();
        if (row is null) return null;
        var assignments = row.Account is null
            ? new List<UserRoleAssignmentEntity>()
            : await GetResidentAssignmentsAsync(db, new List<Guid> { row.Account.AccountId }, now);
        return Map(row.Occupancy, row.Person, row.Account, assignments, now);
    }

    private static async Task<List<UserRoleAssignmentEntity>> GetResidentAssignmentsAsync(
        AppDbContext db, IReadOnlyCollection<Guid> accountIds, DateTime now) =>
        await db.UserRoleAssignments.AsNoTracking().Where(item => accountIds.Contains(item.AccountId)
            && item.RoleKey == "resident" && item.RevokedAtUtc == null
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now))
            .ToListAsync();
}
