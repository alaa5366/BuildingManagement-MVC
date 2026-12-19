using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Resident phone/PIN authentication and resident session scopes.</summary>
public sealed partial class IdentityAccountAuthenticationService
{

    /// <summary>
    /// Issues a resident sign-in result only for the active primary occupant and an active target-schema resident account.
    /// This is used after a valid, single-use QR capability has been consumed; no legacy Resident/UID store is consulted.
    /// </summary>
    public async Task<AuthResult> AuthenticateResidentWithQuickQrAsync(
        string buildingId, string apartmentId, bool requirePinChange = false,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
            return AuthResult.Fail("wrong-credentials");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var matches = await (
            from occupancy in db.ApartmentOccupancies
            join person in db.Persons on occupancy.PersonId equals person.PersonId
            join account in db.UserAccounts on person.PersonId equals account.PersonId
            where occupancy.BuildingId == buildingId
                && occupancy.ApartmentId == apartmentId
                && occupancy.IsPrimary
                && occupancy.ValidFromUtc <= now
                && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)
                && account.AccountStatus == 1
                && !person.IsArchived
            select new { Occupancy = occupancy, Person = person, Account = account })
            .Take(2)
            .ToListAsync(cancellationToken);

        if (matches.Count != 1)
            return AuthResult.Fail("wrong-credentials");

        var match = matches[0];
        if (requirePinChange || match.Account.MustChangePin)
        {
            var normalizedPhone = AuthHelpers.NormalizePhone(match.Person.PrimaryPhone);
            if (string.IsNullOrWhiteSpace(normalizedPhone))
                return AuthResult.Fail("wrong-credentials");
            if (!await ResidentPhonePolicy.IsUniqueForResidentAsync(
                db, match.Person.PersonId, cancellationToken))
                return AuthResult.Fail("wrong-credentials");
        }

        var hasResidentRole = await (
            from assignment in db.UserRoleAssignments.AsNoTracking()
            join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
            where assignment.AccountId == match.Account.AccountId
                && assignment.RoleKey == "resident"
                && role.IsActive
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
                && ((assignment.ScopeType == 1 && assignment.ScopeBuildingId == buildingId && assignment.ScopeApartmentId == null)
                    || (assignment.ScopeType == 2 && assignment.ScopeBuildingId == buildingId && assignment.ScopeApartmentId == apartmentId))
            select assignment.RoleAssignmentId)
            .AnyAsync(cancellationToken);
        if (!hasResidentRole)
            return AuthResult.Fail("wrong-credentials");

        if (requirePinChange)
        {
            // Recovery invalidates existing sessions and forces the resident to choose a new PIN.
            match.Account.MustChangePin = true;
            match.Account.SecurityStamp = Guid.NewGuid().ToString("N");
            match.Account.LastLoginAtUtc = now;
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            await SaveLastLoginAsync(db, match.Account.AccountId, now, cancellationToken);
        }

        var result = AuthResult.Ok(
            uid: match.Account.AccountId.ToString("D"),
            role: "resident",
            email: match.Account.NormalizedEmail ?? "",
            name: match.Person.DisplayName,
            buildingIds: new List<string> { buildingId },
            aptId: apartmentId);
        result.UsesTargetIdentity = true;
        result.SecurityStamp = match.Account.SecurityStamp;
        result.MustChangePin = match.Account.MustChangePin;
        result.Phone = match.Person.PrimaryPhone;
        return result;
    }

    /// <summary>Verifies that the apartment contact phone is the primary target Person phone used for QR recovery.</summary>
    public async Task<bool> IsPrimaryResidentPhoneMatchAsync(
        string buildingId, string apartmentId, string phone, CancellationToken cancellationToken = default)
    {
        var normalized = AuthHelpers.NormalizePhone(phone);
        if (string.IsNullOrWhiteSpace(normalized)) return false;
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var phones = await (
            from occupancy in db.ApartmentOccupancies.AsNoTracking()
            join person in db.Persons.AsNoTracking() on occupancy.PersonId equals person.PersonId
            join account in db.UserAccounts.AsNoTracking() on person.PersonId equals account.PersonId
            where occupancy.BuildingId == buildingId
                && occupancy.ApartmentId == apartmentId
                && occupancy.IsPrimary
                && occupancy.ValidFromUtc <= now
                && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)
                && account.AccountStatus == 1
                && !person.IsArchived
            select new { person.PersonId, person.PrimaryPhone })
            .Take(2)
            .ToListAsync(cancellationToken);
        return phones.Count == 1 &&
            string.Equals(AuthHelpers.NormalizePhone(phones[0].PrimaryPhone), normalized, StringComparison.Ordinal) &&
            await ResidentPhonePolicy.IsUniqueForResidentAsync(db, phones[0].PersonId, cancellationToken);
    }

    /// <summary>
    /// Returns null only when no target account matches the identifier. A matching but
    /// inactive, unauthorized, or incorrectly credentialed account fails closed.
    /// </summary>
    public async Task<AuthResult?> AuthenticateResidentAsync(
        string identifier,
        string credential,
        string? buildingId = null,
        string? apartmentId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || credential is null)
            return AuthResult.Fail("wrong-credentials");

        // SuperAdmin is the only email-login identity; all other roles use mobile + PIN.
        if (identifier.Contains('@'))
            return null;

        var phone = AuthHelpers.NormalizePhone(identifier);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var targetPersonMatchesPhone = false;
        if (!string.IsNullOrEmpty(phone))
        {
            var superAdminPersonIds = await (
                from account in db.UserAccounts.AsNoTracking()
                join assignment in db.UserRoleAssignments.AsNoTracking()
                    on account.AccountId equals assignment.AccountId
                where assignment.RoleKey == "superadmin" && assignment.RevokedAtUtc == null
                select account.PersonId).Distinct().ToListAsync(cancellationToken);
            var phonePeople = await db.Persons.AsNoTracking()
                .Where(person => !person.IsArchived && person.PrimaryPhone != null
                    && !superAdminPersonIds.Contains(person.PersonId))
                .Select(person => new { person.PersonId, person.PrimaryPhone })
                .ToListAsync(cancellationToken);
            var phonePersonMatches = phonePeople.Count(person =>
                string.Equals(AuthHelpers.NormalizePhone(person.PrimaryPhone), phone, StringComparison.Ordinal));
            // A shared contact phone is not an identity key. Allow PIN verification to
            // disambiguate independent accounts; reject only when zero or multiple
            // accounts validate the supplied credential.
            targetPersonMatchesPhone = phonePersonMatches > 0;
        }

        var now = DateTime.UtcNow;
        var matches = new List<(UserAccountEntity Account, PersonEntity Person)>();

        if (!string.IsNullOrEmpty(phone))
        {
            // Resolve Resident sign-in only against accounts that currently hold
            // an active Resident grant. A shared contact phone may also belong to
            // an Admin account; that separate role must not make the Resident PIN
            // appear ambiguous. Disabled/expired/revoked Resident grants are not
            // eligible candidates and still fail closed when no active account matches.
            var phoneCandidates = await (
                from account in db.UserAccounts
                join person in db.Persons on account.PersonId equals person.PersonId
                join assignment in db.UserRoleAssignments on account.AccountId equals assignment.AccountId
                join role in db.RoleDefinitions on assignment.RoleKey equals role.RoleKey
                where person.PrimaryPhone != null && !person.IsArchived
                    && account.AccountStatus == 1
                    && assignment.RoleKey == "resident"
                    && role.IsActive
                    && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    && assignment.RevokedAtUtc == null
                    && db.ApartmentOccupancies.Any(occupancy =>
                        occupancy.PersonId == person.PersonId
                        && occupancy.ValidFromUtc <= now
                        && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)
                        && ((assignment.ScopeType == 1
                                && assignment.ScopeBuildingId == occupancy.BuildingId
                                && assignment.ScopeApartmentId == null)
                            || (assignment.ScopeType == 2
                                && assignment.ScopeBuildingId == occupancy.BuildingId
                                && assignment.ScopeApartmentId == occupancy.ApartmentId)))
                select new { Account = account, Person = person })
                .Distinct()
                .ToListAsync(cancellationToken);
            foreach (var candidate in phoneCandidates.Where(item =>
                string.Equals(AuthHelpers.NormalizePhone(item.Person.PrimaryPhone), phone, StringComparison.Ordinal)))
            {
                if (!matches.Any(item => item.Account.AccountId == candidate.Account.AccountId))
                    matches.Add((candidate.Account, candidate.Person));
            }
        }

        if (matches.Count == 0)
            return targetPersonMatchesPhone
                ? AuthResult.Fail("wrong-credentials")
                : null;

        var candidateAccountIds = matches.Select(item => item.Account.AccountId).ToArray();
        // Verify the submitted PIN against each independent account sharing this phone.
        // Authentication succeeds only when exactly one account validates it.
        var credentials = await db.UserCredentials.AsNoTracking()
            .Where(item => candidateAccountIds.Contains(item.AccountId)
                && item.CredentialType == 0
                && item.RevokedAtUtc == null
                && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.AccountId, item.CredentialHash, item.HashAlgorithm })
            .ToListAsync(cancellationToken);

        var credentialMatches = matches.Where(candidate => credentials.Any(item =>
            item.AccountId == candidate.Account.AccountId
            && (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
            && _hasher.Verify(credential, item.CredentialHash))).ToList();
        if (credentialMatches.Count != 1)
            return AuthResult.Fail("wrong-credentials");

        var match = credentialMatches[0];
        var hasSuperAdminAssignment = await db.UserRoleAssignments.AsNoTracking().AnyAsync(item =>
            item.AccountId == match.Account.AccountId && item.RoleKey == "superadmin" && item.RevokedAtUtc == null,
            cancellationToken);
        if (hasSuperAdminAssignment || match.Account.AccountStatus != 1 || match.Person.IsArchived)
            return AuthResult.Fail("wrong-credentials");

        var occupancies = await db.ApartmentOccupancies.AsNoTracking()
            .Where(item => item.PersonId == match.Person.PersonId
                && item.ValidFromUtc <= now
                && (item.ValidToUtc == null || item.ValidToUtc > now)
                && (buildingId == null || item.BuildingId == buildingId)
                && (apartmentId == null || item.ApartmentId == apartmentId))
            .GroupBy(item => new { item.BuildingId, item.ApartmentId })
            .Select(group => new
            {
                group.Key.BuildingId,
                group.Key.ApartmentId,
                IsPrimary = group.Max(item => item.IsPrimary ? 1 : 0),
                ValidFromUtc = group.Max(item => item.ValidFromUtc)
            })
            .OrderByDescending(item => item.IsPrimary)
            .ThenByDescending(item => item.ValidFromUtc)
            .ToListAsync(cancellationToken);

        var residentScopes = new List<ResidentLoginScope>();
        foreach (var occupancy in occupancies)
        {
            var roleExists = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
                where assignment.AccountId == match.Account.AccountId
                      && assignment.RoleKey == "resident"
                      && role.IsActive
                      && assignment.ValidFromUtc <= now
                      && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                      && assignment.RevokedAtUtc == null
                      && (
                          (assignment.ScopeType == 1 && assignment.ScopeBuildingId == occupancy.BuildingId
                              && assignment.ScopeApartmentId == null) ||
                          (assignment.ScopeType == 2 && assignment.ScopeBuildingId == occupancy.BuildingId
                              && assignment.ScopeApartmentId == occupancy.ApartmentId))
                select assignment.RoleAssignmentId)
                .AnyAsync(cancellationToken);
            if (roleExists)
                residentScopes.Add(new ResidentLoginScope
                {
                    BuildingId = occupancy.BuildingId,
                    ApartmentId = occupancy.ApartmentId
                });
        }

        // Only active, explicitly scoped Resident grants authorize apartment access.
        if (residentScopes.Count == 0)
            return AuthResult.Fail("wrong-credentials");
        var primaryScope = residentScopes[0];

        await SaveLastLoginAsync(db, match.Account.AccountId, now, cancellationToken);

        var result = AuthResult.Ok(
            uid: match.Account.AccountId.ToString("D"),
            role: "resident",
            email: match.Account.NormalizedEmail ?? "",
            name: match.Person.DisplayName,
            buildingIds: new List<string> { primaryScope.BuildingId },
            aptId: primaryScope.ApartmentId);
        result.ResidentScopes = residentScopes;
        result.UsesTargetIdentity = true;
        result.SecurityStamp = match.Account.SecurityStamp;
        result.MustChangePin = match.Account.MustChangePin;
        return result;
    }

    /// <summary>Changes the PIN for the specified resident account after validating the current credentials.</summary>

    /// <summary>Changes the PIN for the authenticated resident account.</summary>
    public async Task<bool> ChangeResidentPinAsync(
        Guid accountId,
        string expectedSecurityStamp,
        string newPin,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrEmpty(newPin) || newPin.Length < 4 || newPin.Length > 12 || newPin.Any(character => character < '0' || character > '9')
            || string.Equals(newPin, "1234", StringComparison.Ordinal))
            return false;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);
        var account = await db.UserAccounts.SingleOrDefaultAsync(
            item => item.AccountId == accountId, cancellationToken);
        if (account is null || !account.MustChangePin ||
            !string.Equals(account.SecurityStamp, expectedSecurityStamp, StringComparison.Ordinal) ||
            account.AccountStatus != 1)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var now = DateTime.UtcNow;
        var currentCredentials = await db.UserCredentials
            .Where(item => item.AccountId == accountId && item.CredentialType == 0
                && item.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        var replacementId = Guid.NewGuid();
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = replacementId,
            AccountId = accountId,
            CredentialType = 0,
            CredentialHash = _hasher.HashPin(newPin),
            HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = now
        });
        foreach (var credential in currentCredentials)
        {
            credential.RevokedAtUtc = now;
            credential.ReplacedByCredentialId = replacementId;
        }

        account.MustChangePin = false;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    /// <summary>Apartment-wide PIN reset is disabled for individual resident accounts.</summary>
    public Task<int> ResetApartmentResidentPinsAsync(
        string buildingId, string apartmentId, string newPin, string actorReference,
        CancellationToken cancellationToken = default)
    {
        // An apartment QR link cannot prove which individual resident is requesting a
        // credential change. Each resident PIN must be reset against that person's account.
        return Task.FromResult(0);
    }
}
