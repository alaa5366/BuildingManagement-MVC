using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Administrator queries.</summary>
public sealed partial class AdminManagementService
{

    /// <summary> Gets or previews data through GetAdminsAsync. </summary>
    public async Task<List<AppUserDoc>> GetAdminsAsync(string? buildingId = null)
    {
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var rows = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            where (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin") && assignment.ScopeType == 1
                && (assignment.RevokedAtUtc == null || assignment.RevocationReason == "Administrator account deactivated")
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && (buildingId == null || assignment.ScopeBuildingId == buildingId)
            select new
            {
                Account = account, Person = person, assignment.ScopeBuildingId,
                assignment.RevokedAtUtc, assignment.ValidFromUtc, assignment.ValidToUtc
            })
            .ToListAsync();

        var result = new List<AppUserDoc>();
        foreach (var group in rows.GroupBy(x => x.Account.AccountId))
        {
            var first = group.First();
            var buildings = group.Select(x => x.ScopeBuildingId).Where(x => x != null)
                .Cast<string>().Distinct(StringComparer.Ordinal).ToList();
            var activeBuildings = group.Where(x => x.RevokedAtUtc == null
                    && x.ValidFromUtc <= now && (x.ValidToUtc == null || x.ValidToUtc > now))
                .Select(x => x.ScopeBuildingId).Where(x => x != null).Cast<string>()
                .Distinct(StringComparer.Ordinal).ToList();
            // Keep the configured permission profile visible for disabled admins too.
            var permissions = await GetEffectivePermissionsAsync(db, first.Account.AccountId, buildings, now);
            var adminActive = first.Account.AccountStatus == 1 && activeBuildings.Count > 0;
            result.Add(Map(first.Account, first.Person, buildings, permissions, adminActive));
        }
        return result.OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary> Gets or previews data through GetAdminAsync. </summary>
    public async Task<AppUserDoc?> GetAdminAsync(string uid)
    {
        if (!Guid.TryParse(uid, out var accountId)) return null;
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        var record = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where account.AccountId == accountId
            select new { Account = account, Person = person }).SingleOrDefaultAsync();
        if (record is null) return null;

        var assignments = await db.UserRoleAssignments.AsNoTracking()
            .Where(item => item.AccountId == accountId && (item.RoleKey == "admin" || item.RoleKey == "building-admin")
                && item.ScopeType == 1
                && (item.RevokedAtUtc == null || item.RevocationReason == "Administrator account deactivated")
                && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now))
            .ToListAsync();
        if (assignments.Count == 0) return null;
        var buildings = assignments.Select(item => item.ScopeBuildingId!).Distinct().ToList();
        var activeBuildings = assignments.Where(item => item.RevokedAtUtc == null)
            .Select(item => item.ScopeBuildingId!).Distinct().ToList();
        // A disabled administrator still retains a permission profile for review/reactivation.
        var permissions = await GetEffectivePermissionsAsync(db, accountId, buildings, now);
        var adminActive = record.Account.AccountStatus == 1 && activeBuildings.Count > 0;
        return Map(record.Account, record.Person, buildings, permissions, adminActive);
    }

    private static async Task<List<string>> GetEffectivePermissionsAsync(
        AppDbContext db, Guid accountId, IReadOnlyCollection<string> buildingIds, DateTime now)
    {
        if (buildingIds.Count == 0) return new List<string>();
        var basePermissions = await db.RolePermissions.AsNoTracking()
            .Where(item => (item.RoleKey == "admin" || item.RoleKey == "building-admin") && item.Effect == 1)
            .Select(item => item.PermissionKey).Distinct().ToListAsync();
        var overrides = await db.AccountPermissionOverrides.AsNoTracking()
            .Where(item => item.AccountId == accountId && item.ScopeType == 1
                && item.ScopeBuildingId != null && buildingIds.Contains(item.ScopeBuildingId)
                && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)
                && item.RevokedAtUtc == null)
            .ToListAsync();
        var perBuilding = buildingIds.Select(buildingId =>
        {
            var scoped = overrides.Where(item => item.ScopeBuildingId == buildingId).ToList();
            return basePermissions.Where(permission => !scoped.Any(item =>
                    item.PermissionKey == permission && item.Effect == 0))
                .Concat(scoped.Where(item => item.Effect == 1).Select(item => item.PermissionKey))
                .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        }).ToList();
        return perBuilding.Skip(1).Aggregate(perBuilding[0], (current, next) =>
        {
            current.IntersectWith(next);
            return current;
        }).OrderBy(value => value, StringComparer.Ordinal).ToList();
    }
}
