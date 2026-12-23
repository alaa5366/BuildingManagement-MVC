using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Building administrator authentication and permission resolution.</summary>
public sealed partial class IdentityAccountAuthenticationService
{

    /// <summary>
    /// Authenticates every independent Admin account that matches the submitted phone and PIN,
    /// returning one independently scoped context per authorized building.
    /// A shared phone/PIN may intentionally identify several separate customer Admin accounts.
    /// </summary>
    public async Task<List<AuthResult>> AuthenticateAdminContextsAsync(
        string identifier, string credential, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Contains('@') || credential is null)
            return new List<AuthResult>();

        var normalizedPhone = AuthHelpers.NormalizePhone(identifier);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
            return new List<AuthResult>();

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var candidates = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where person.PrimaryPhone != null
                && account.AccountStatus == 1
                && !person.IsArchived
                && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                && definition.IsActive
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
                && assignment.ScopeType == 1
                && assignment.ScopeBuildingId != null
            select new { Account = account, Person = person })
            .Distinct()
            .ToListAsync(cancellationToken);

        var matchingCandidates = candidates
            .Where(candidate => string.Equals(
                AuthHelpers.NormalizePhone(candidate.Person.PrimaryPhone),
                normalizedPhone,
                StringComparison.Ordinal))
            .GroupBy(candidate => candidate.Account.AccountId)
            .Select(group => group.First())
            .ToList();
        if (matchingCandidates.Count == 0)
            return new List<AuthResult>();

        var candidateAccountIds = matchingCandidates
            .Select(candidate => candidate.Account.AccountId)
            .ToArray();
        var candidateCredentials = await db.UserCredentials.AsNoTracking()
            .Where(item => candidateAccountIds.Contains(item.AccountId)
                && item.CredentialType == 0
                && item.RevokedAtUtc == null
                && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.AccountId, item.CredentialHash, item.HashAlgorithm })
            .ToListAsync(cancellationToken);

        // Verify independently per account. Unlike the legacy single-account API,
        // multiple matching accounts are retained as separate selectable contexts.
        var credentialMatches = matchingCandidates.Where(candidate =>
            candidateCredentials.Any(item =>
                item.AccountId == candidate.Account.AccountId
                && (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
                && _hasher.Verify(credential, item.CredentialHash)))
            .ToList();
        if (credentialMatches.Count == 0)
            return new List<AuthResult>();

        var results = new List<AuthResult>();
        foreach (var match in credentialMatches)
        {
            var hasSuperAdminRole = await db.UserRoleAssignments.AsNoTracking().AnyAsync(
                assignment => assignment.AccountId == match.Account.AccountId
                    && assignment.RoleKey == "superadmin"
                    && assignment.RevokedAtUtc == null,
                cancellationToken);
            if (hasSuperAdminRole || match.Account.AccountStatus != 1 || match.Person.IsArchived)
                continue;

            var buildingIds = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == match.Account.AccountId
                    && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                    && definition.IsActive
                    && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    && assignment.RevokedAtUtc == null
                    && assignment.ScopeType == 1
                    && assignment.ScopeBuildingId != null
                select assignment.ScopeBuildingId!)
                .Distinct()
                .ToListAsync(cancellationToken);

            foreach (var buildingId in buildingIds)
            {
                var basePermissions = await db.RolePermissions.AsNoTracking()
                    .Where(item => (item.RoleKey == "admin" || item.RoleKey == "building-admin")
                        && item.Effect == 1)
                    .Select(item => item.PermissionKey)
                    .Distinct()
                    .ToListAsync(cancellationToken);
                var overrides = await db.AccountPermissionOverrides.AsNoTracking()
                    .Where(item => item.AccountId == match.Account.AccountId
                        && item.ScopeType == 1
                        && item.ScopeBuildingId == buildingId
                        && item.ValidFromUtc <= now
                        && (item.ValidToUtc == null || item.ValidToUtc > now)
                        && item.RevokedAtUtc == null)
                    .ToListAsync(cancellationToken);
                var permissions = basePermissions
                    .Where(permission => !overrides.Any(item =>
                        item.PermissionKey == permission && item.Effect == 0))
                    .Concat(overrides.Where(item => item.Effect == 1).Select(item => item.PermissionKey))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToList();

                var result = AuthResult.Ok(
                    uid: match.Account.AccountId.ToString("D"),
                    role: "admin",
                    email: match.Account.NormalizedEmail ?? match.Person.PrimaryEmail ?? "",
                    name: match.Person.DisplayName,
                    buildingIds: new List<string> { buildingId },
                    permissions: permissions);
                result.UsesTargetIdentity = true;
                result.SecurityStamp = match.Account.SecurityStamp;
                result.MustChangePin = match.Account.MustChangePin;
                result.Phone = match.Person.PrimaryPhone;
                results.Add(result);
            }
        }

        if (results.Count > 0)
        {
            var matchedAccountIds = credentialMatches
                .Where(match => results.Any(result => result.Uid == match.Account.AccountId.ToString("D")))
                .Select(match => match.Account.AccountId)
                .Distinct()
                .ToArray();
            foreach (var accountId in matchedAccountIds)
                await SaveLastLoginAsync(db, accountId, now, cancellationToken);
        }

        return results;
    }

    /// <returns>Null only when no target admin identity owns the phone; a matching target identity always fails closed.</returns>
    public async Task<AuthResult?> AuthenticateAdminAsync(
        string identifier, string credential, string? buildingId = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Contains('@') || credential is null)
            return AuthResult.Fail("wrong-credentials");
        var normalizedPhone = AuthHelpers.NormalizePhone(identifier);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
            return AuthResult.Fail("wrong-credentials");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        // Resolve mobile identity inside the selected Admin authorization scope.
        // Resident and Admin roles may coexist for one person; Resident-only records
        // sharing a contact phone do not block a unique Admin account in this building.
        // Multiple Admin accounts in the same scope continue to fail closed.
        var candidates = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            join assignment in db.UserRoleAssignments.AsNoTracking() on account.AccountId equals assignment.AccountId
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where person.PrimaryPhone != null
                && account.AccountStatus == 1
                && !person.IsArchived
                && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                && definition.IsActive
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
                && assignment.ScopeType == 1
                && assignment.ScopeBuildingId != null
                && (buildingId == null || assignment.ScopeBuildingId == buildingId)
            select new { Account = account, Person = person })
            .Distinct()
            .ToListAsync(cancellationToken);
        var matchingCandidates = candidates.Where(candidate => string.Equals(
            AuthHelpers.NormalizePhone(candidate.Person.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
            .GroupBy(candidate => candidate.Account.AccountId)
            .Select(group => group.First())
            .ToList();
        if (matchingCandidates.Count == 0) return null;

        var candidateAccountIds = matchingCandidates.Select(candidate => candidate.Account.AccountId).ToArray();
        var candidateCredentials = await db.UserCredentials.AsNoTracking()
            .Where(item => candidateAccountIds.Contains(item.AccountId) && item.CredentialType == 0
                && item.RevokedAtUtc == null && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.AccountId, item.CredentialHash, item.HashAlgorithm })
            .ToListAsync(cancellationToken);
        var credentialMatches = matchingCandidates.Where(candidate => candidateCredentials.Any(item =>
            item.AccountId == candidate.Account.AccountId
            && (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
            && _hasher.Verify(credential, item.CredentialHash))).ToList();
        if (credentialMatches.Count != 1) return AuthResult.Fail("wrong-credentials");

        var match = credentialMatches[0];
        var hasSuperAdminRole = await db.UserRoleAssignments.AsNoTracking().AnyAsync(
            assignment => assignment.AccountId == match.Account.AccountId
                && assignment.RoleKey == "superadmin" && assignment.RevokedAtUtc == null,
            cancellationToken);
        if (hasSuperAdminRole) return AuthResult.Fail("wrong-credentials");

        var adminAssignments = await (
            from assignment in db.UserRoleAssignments.AsNoTracking()
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where assignment.AccountId == match.Account.AccountId && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                && definition.IsActive && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null && assignment.ScopeType == 1
                && assignment.ScopeBuildingId != null
            select assignment.ScopeBuildingId!).Distinct().ToListAsync(cancellationToken);
        if (adminAssignments.Count == 0) return null;
        if (buildingId != null && !adminAssignments.Contains(buildingId, StringComparer.Ordinal))
            return AuthResult.Fail("wrong-credentials");
        if (match.Account.AccountStatus != 1 || match.Person.IsArchived)
            return AuthResult.Fail("wrong-credentials");

        var scopedBuildings = buildingId == null ? adminAssignments : new List<string> { buildingId };
        var basePermissions = await db.RolePermissions.AsNoTracking()
            .Where(item => (item.RoleKey == "admin" || item.RoleKey == "building-admin") && item.Effect == 1)
            .Select(item => item.PermissionKey).Distinct().ToListAsync(cancellationToken);
        var permissionOverrides = await db.AccountPermissionOverrides.AsNoTracking()
            .Where(item => item.AccountId == match.Account.AccountId && item.ScopeType == 1
                && item.ScopeBuildingId != null && scopedBuildings.Contains(item.ScopeBuildingId)
                && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)
                && item.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);
        var effectivePerBuilding = scopedBuildings.Select(scopeBuildingId =>
        {
            var scoped = permissionOverrides.Where(item => item.ScopeBuildingId == scopeBuildingId).ToList();
            return basePermissions.Where(permission => !scoped.Any(item =>
                    item.PermissionKey == permission && item.Effect == 0))
                .Concat(scoped.Where(item => item.Effect == 1).Select(item => item.PermissionKey))
                .Distinct(StringComparer.Ordinal).ToHashSet(StringComparer.Ordinal);
        }).ToList();
        var permissions = effectivePerBuilding.Skip(1).Aggregate(effectivePerBuilding[0], (current, next) =>
        {
            current.IntersectWith(next);
            return current;
        }).OrderBy(value => value, StringComparer.Ordinal).ToList();

        await SaveLastLoginAsync(db, match.Account.AccountId, now, cancellationToken);

        var result = AuthResult.Ok(
            uid: match.Account.AccountId.ToString("D"),
            role: "admin",
            email: match.Account.NormalizedEmail ?? match.Person.PrimaryEmail ?? "",
            name: match.Person.DisplayName,
            buildingIds: buildingId == null ? adminAssignments : new List<string> { buildingId },
            permissions: permissions);
        result.UsesTargetIdentity = true;
        result.SecurityStamp = match.Account.SecurityStamp;
        result.MustChangePin = match.Account.MustChangePin;
        result.Phone = match.Person.PrimaryPhone;
        return result;
    }
}
