using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Defines phone uniqueness for resident sign-in identities. Admin-only and
/// SuperAdmin-only contact records are not resident phone-login identities;
/// unprovisioned people remain part of the check to prevent future collisions.
/// </summary>
public static class ResidentPhonePolicy
{
    /// <summary>
    /// Determines whether the person's normalized phone is valid and unique among resident sign-in identities.
    /// </summary>
    /// <param name="db">The application database context.</param>
    /// <param name="personId">The person whose phone number is being validated.</param>
    /// <param name="cancellationToken">A token used to cancel the database operations.</param>
    /// <returns><see langword="true"/> when the phone is valid and belongs uniquely to the person; otherwise, <see langword="false"/>.</returns>
    public static async Task<bool> IsUniqueForResidentAsync(
        AppDbContext db, Guid personId, CancellationToken cancellationToken = default)
    {
        var person = await db.Persons.AsNoTracking()
            .Where(item => item.PersonId == personId && !item.IsArchived)
            .Select(item => new { item.PersonId, item.PrimaryPhone })
            .SingleOrDefaultAsync(cancellationToken);

        if (person?.PrimaryPhone is null)
            return false;

        var normalizedPhone = AuthHelpers.NormalizePhone(person.PrimaryPhone);
        if (normalizedPhone.Length is < 9 or > 16 || normalizedPhone[0] != '+' ||
            normalizedPhone.Skip(1).Any(character => !char.IsDigit(character)) || normalizedPhone[1] == '0')
            return false;

        var now = DateTime.UtcNow;
        var residentPersonIds = await (
            from account in db.UserAccounts.AsNoTracking()
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where assignment.RoleKey == "resident"
                && definition.IsActive
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
            select account.PersonId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var adminOnlyPersonIds = await (
            from account in db.UserAccounts.AsNoTracking()
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            where (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin" ||
                   assignment.RoleKey == "superadmin")
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
            select account.PersonId)
            .Distinct()
            .ToListAsync(cancellationToken);

        var excludedAdminOnlyIds = adminOnlyPersonIds.Except(residentPersonIds).ToArray();
        var people = await db.Persons.AsNoTracking()
            .Where(item => !item.IsArchived && item.PrimaryPhone != null
                && !excludedAdminOnlyIds.Contains(item.PersonId))
            .Select(item => new { item.PersonId, item.PrimaryPhone })
            .ToListAsync(cancellationToken);

        var matchingPersonIds = people
            .Where(item => string.Equals(
                AuthHelpers.NormalizePhone(item.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
            .Select(item => item.PersonId)
            .Distinct()
            .ToArray();

        return matchingPersonIds.Length == 1 && matchingPersonIds[0] == personId;
    }
}
