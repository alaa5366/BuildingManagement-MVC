using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Defines phone uniqueness for resident sign-in identities. Admin-only and
/// SuperAdmin-only contact records are not resident phone-login identities.
/// </summary>
public static class ResidentPhonePolicy
{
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
        var residentPhoneOwners = await (
            from account in db.UserAccounts.AsNoTracking()
            join candidate in db.Persons.AsNoTracking() on account.PersonId equals candidate.PersonId
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where assignment.RoleKey == "resident"
                && definition.IsActive
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
                && !candidate.IsArchived
                && candidate.PrimaryPhone != null
            select new { candidate.PersonId, candidate.PrimaryPhone })
            .Distinct()
            .ToListAsync(cancellationToken);

        var matchingPersonIds = residentPhoneOwners
            .Where(item => string.Equals(
                AuthHelpers.NormalizePhone(item.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
            .Select(item => item.PersonId)
            .Distinct()
            .ToArray();

        return matchingPersonIds.Length == 1 && matchingPersonIds[0] == personId;
    }
}
