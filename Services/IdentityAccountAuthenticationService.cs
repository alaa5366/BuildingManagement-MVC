using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Authenticates resident, admin, and allow-listed SuperAdmin accounts against target identity tables.</summary>
public sealed class IdentityAccountAuthenticationService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IPasswordHasher _hasher;
    private readonly ILogger<IdentityAccountAuthenticationService>? _logger;

    public IdentityAccountAuthenticationService(
        IDbContextFactory<AppDbContext> dbFactory,
        IPasswordHasher hasher,
        ILogger<IdentityAccountAuthenticationService>? logger = null)
    {
        _dbFactory = dbFactory;
        _hasher = hasher;
        _logger = logger;
    }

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


    /// <summary>Authenticates an allow-listed SuperAdmin against the target identity schema.</summary>
    public async Task<AuthResult> AuthenticateSuperAdminAsync(
        string email, string password, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail) ||
            !SuperAdminIdentityPolicy.IsEmailAllowed(normalizedEmail) || string.IsNullOrEmpty(password))
            return AuthResult.Fail("wrong-credentials");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var match = await (
            from account in db.UserAccounts
            join person in db.Persons on account.PersonId equals person.PersonId
            where account.NormalizedEmail == normalizedEmail
            select new { Account = account, Person = person })
            .SingleOrDefaultAsync(cancellationToken);

        if (match is null || match.Account.AccountStatus != 1 || match.Person.IsArchived)
            return AuthResult.Fail("wrong-credentials");

        var now = DateTime.UtcNow;
        var hasGlobalSuperAdminRole = await (
            from assignment in db.UserRoleAssignments.AsNoTracking()
            join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
            where assignment.AccountId == match.Account.AccountId
                && assignment.RoleKey == "superadmin" && definition.IsActive
                && assignment.ScopeType == 0 && assignment.ScopeBuildingId == null
                && assignment.ScopeApartmentId == null && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null
            select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        if (!hasGlobalSuperAdminRole) return AuthResult.Fail("wrong-credentials");

        var credentials = await db.UserCredentials.AsNoTracking()
            .Where(item => item.AccountId == match.Account.AccountId && item.CredentialType == 0
                && item.RevokedAtUtc == null && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.CredentialHash, item.HashAlgorithm })
            .Take(8).ToListAsync(cancellationToken);
        var valid = credentials.Any(item =>
            (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
            && _hasher.Verify(password, item.CredentialHash));
        if (!valid) return AuthResult.Fail("wrong-credentials");

        var permissions = await db.RolePermissions.AsNoTracking()
            .Where(item => item.RoleKey == "superadmin" && item.Effect == 1)
            .Select(item => item.PermissionKey).Distinct().ToListAsync(cancellationToken);

        await SaveLastLoginAsync(db, match.Account.AccountId, now, cancellationToken);

        var result = AuthResult.Ok(
            match.Account.AccountId.ToString("D"), "superadmin",
            match.Account.NormalizedEmail ?? normalizedEmail,
            match.Person.DisplayName, new List<string>(), permissions: permissions);
        result.UsesTargetIdentity = true;
        result.SecurityStamp = match.Account.SecurityStamp;
        return result;
    }

    /// <summary>
    /// Explicit one-time bootstrap for an already-existing allow-listed SuperAdmin identity.
    /// It never changes an existing password and stores only a BCrypt hash.
    /// </summary>
    public async Task<bool> BootstrapSuperAdminAsync(
        string email, string password, CancellationToken cancellationToken = default)
    {
        var normalizedEmail = email?.Trim().ToUpperInvariant();
        if (string.IsNullOrWhiteSpace(normalizedEmail) ||
            !SuperAdminIdentityPolicy.IsEmailAllowed(normalizedEmail) ||
            string.IsNullOrWhiteSpace(password) || password.Length < 14)
            return false;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            IsolationLevel.Serializable, cancellationToken);

        var match = await (
            from account in db.UserAccounts
            join person in db.Persons on account.PersonId equals person.PersonId
            where account.NormalizedEmail == normalizedEmail
            select new { Account = account, Person = person })
            .SingleOrDefaultAsync(cancellationToken);
        if (match is null || match.Account.AccountStatus != 1 || match.Person.IsArchived)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        var now = DateTime.UtcNow;
        var activeCredentials = await db.UserCredentials.AsNoTracking()
            .Where(item => item.AccountId == match.Account.AccountId && item.CredentialType == 0
                && item.RevokedAtUtc == null && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .Select(item => new { item.CredentialHash, item.HashAlgorithm })
            .ToListAsync(cancellationToken);
        if (activeCredentials.Count > 0)
        {
            var alreadyConfiguredWithSuppliedPassword = activeCredentials.Any(item =>
                (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
                && _hasher.Verify(password, item.CredentialHash));
            await transaction.RollbackAsync(cancellationToken);
            return alreadyConfiguredWithSuppliedPassword;
        }

        var role = await db.RoleDefinitions.SingleOrDefaultAsync(
            item => item.RoleKey == "superadmin", cancellationToken);
        if (role is null)
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "superadmin", DisplayName = "Super Administrator",
                IsSystemRole = true, IsActive = true
            });
        }
        else if (!role.IsActive)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        // Grant only code-catalogued permissions that explicitly support global system scope.
        // MFA-required operations remain protected by AuthorizationEvaluator step-up checks.
        var systemPermissions = DefaultAuthorizationPermissionCatalog.SystemGrantablePermissions;
        var existingPermissionKeys = await db.RolePermissions.AsNoTracking()
            .Where(item => item.RoleKey == "superadmin")
            .Select(item => item.PermissionKey).ToListAsync(cancellationToken);
        foreach (var permission in systemPermissions)
        {
            if (!existingPermissionKeys.Contains(permission.Key, StringComparer.Ordinal))
            {
                db.RolePermissions.Add(new RolePermissionEntity
                {
                    RoleKey = "superadmin", PermissionKey = permission.Key, Effect = 1
                });
            }
        }

        var assignmentExists = await db.UserRoleAssignments.AnyAsync(item =>
            item.AccountId == match.Account.AccountId && item.RoleKey == "superadmin"
            && item.ScopeType == 0 && item.ScopeBuildingId == null && item.ScopeApartmentId == null
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)
            && item.RevokedAtUtc == null, cancellationToken);
        if (!assignmentExists)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = match.Account.AccountId,
                RoleKey = "superadmin", ScopeType = 0, ValidFromUtc = now,
                GrantedAtUtc = now, GrantReason = "Explicit one-time SuperAdmin bootstrap."
            });
        }

        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(), AccountId = match.Account.AccountId,
            CredentialType = 0, CredentialHash = _hasher.Hash(password),
            HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = now
        });
        // Invalidate any previously issued sessions for this account.
        match.Account.SecurityStamp = Guid.NewGuid().ToString("N");
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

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


    /// <summary>
    /// Authenticates active tenant memberships with the canonical phone/PIN credential and returns one selectable context per tenant.
    /// Tenant membership is independent of resident and building-admin role assignments.
    /// </summary>
    public async Task<List<AuthResult>> AuthenticateTenantMembershipContextsAsync(
        string identifier, string credential, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Contains('@') || credential is null)
            return new List<AuthResult>();
        var normalizedPhone = AuthHelpers.NormalizePhone(identifier);
        if (string.IsNullOrWhiteSpace(normalizedPhone))
            return new List<AuthResult>();

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;
        var phonePeople = await db.Persons.AsNoTracking()
            .Where(person => !person.IsArchived && person.PrimaryPhone != null)
            .Select(person => new { person.PersonId, person.PrimaryPhone })
            .ToListAsync(cancellationToken);
        var matchingPersonIds = phonePeople.Where(person => string.Equals(
                AuthHelpers.NormalizePhone(person.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
            .Select(person => person.PersonId).Distinct().ToArray();
        if (matchingPersonIds.Length == 0) return new List<AuthResult>();
        var candidates = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            join membership in db.TenantMemberships.AsNoTracking() on account.AccountId equals membership.AccountId
            join tenant in db.Tenants.AsNoTracking() on membership.TenantId equals tenant.TenantId
            where matchingPersonIds.Contains(person.PersonId)
                && account.AccountStatus == 1 && !person.IsArchived
                && membership.Status == TenantMembershipStatus.Active
                && (membership.Role == TenantMembershipRole.Owner || membership.Role == TenantMembershipRole.Administrator || membership.Role == TenantMembershipRole.BillingManager)
                && tenant.Status == TenantStatus.Active
            select new { Account = account, Person = person, Membership = membership, Tenant = tenant })
            .ToListAsync(cancellationToken);

        var matchingCandidates = candidates
            .GroupBy(candidate => candidate.Account.AccountId)
            .Select(group => group.First())
            .ToList();
        if (matchingCandidates.Count == 0) return new List<AuthResult>();

        var accountIds = matchingCandidates.Select(candidate => candidate.Account.AccountId).ToArray();
        var credentials = await db.UserCredentials.AsNoTracking()
            .Where(item => accountIds.Contains(item.AccountId) && item.CredentialType == 0
                && item.RevokedAtUtc == null && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new { item.AccountId, item.CredentialHash, item.HashAlgorithm })
            .ToListAsync(cancellationToken);
        var credentialMatches = matchingCandidates.Where(candidate => credentials.Any(item =>
            item.AccountId == candidate.Account.AccountId
            && (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
            && _hasher.Verify(credential, item.CredentialHash))).ToList();
        if (credentialMatches.Count != 1) return new List<AuthResult>();

        var matchedAccountId = credentialMatches[0].Account.AccountId;
        return candidates.Where(candidate => candidate.Account.AccountId == matchedAccountId)
            .GroupBy(candidate => candidate.Membership.TenantId)
            .Select(group => group.First())
            .Select(candidate =>
            {
                var result = AuthResult.Ok(
                    uid: candidate.Account.AccountId.ToString("D"),
                    role: "tenantbilling",
                    email: candidate.Account.NormalizedEmail ?? candidate.Person.PrimaryEmail ?? "",
                    name: candidate.Person.DisplayName,
                    buildingIds: new List<string>());
                result.UsesTargetIdentity = true;
                result.SecurityStamp = candidate.Account.SecurityStamp;
                result.MustChangePin = candidate.Account.MustChangePin;
                result.Phone = candidate.Person.PrimaryPhone;
                result.TenantId = candidate.Tenant.TenantId;
                result.TenantRole = candidate.Membership.Role.ToString();
                result.TenantName = candidate.Tenant.Name;
                return result;
            }).ToList();
    }
    /// <summary>
    /// Resolves the tenant from the authenticated building scope and requires an active tenant membership.
    /// Unassigned buildings and mixed or cross-tenant scopes fail closed for customer sign-in.
    /// </summary>
    public async Task<TenantSignInContext> ResolveTenantSignInContextAsync(
        AuthResult result,
        CancellationToken cancellationToken = default)
    {
        if (!result.Success)
            return new TenantSignInContext(false, null);
        if (result.Role == "tenantbilling")
        {
            if (!result.TenantId.HasValue || string.IsNullOrWhiteSpace(result.TenantRole) ||
                !Guid.TryParse(result.Uid, out var tenantAccountId))
                return new TenantSignInContext(false, null);

            await using var tenantDb = await _dbFactory.CreateDbContextAsync(cancellationToken);
            var membershipValid = await (
                from membership in tenantDb.TenantMemberships.AsNoTracking()
                join tenant in tenantDb.Tenants.AsNoTracking() on membership.TenantId equals tenant.TenantId
                where membership.AccountId == tenantAccountId
                    && membership.TenantId == result.TenantId.Value
                    && membership.Status == TenantMembershipStatus.Active
                    && membership.Role.ToString() == result.TenantRole
                    && tenant.Status == TenantStatus.Active
                select membership.MembershipId).AnyAsync(cancellationToken);
            return new TenantSignInContext(membershipValid, membershipValid ? result.TenantId : null);
        }
        if (result.Role == "superadmin" || !result.UsesTargetIdentity)
            return new TenantSignInContext(true, null);

        var buildingIds = result.BuildingIds
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (buildingIds.Length == 0)
            return new TenantSignInContext(false, null);

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var buildings = await db.Buildings.AsNoTracking()
            .Where(building => buildingIds.Contains(building.Id))
            .Select(building => new { building.Id, building.TenantId })
            .ToListAsync(cancellationToken);
        if (buildings.Count != buildingIds.Length)
            return new TenantSignInContext(false, null);

        var tenantIds = buildings.Select(building => building.TenantId).Distinct().ToArray();
        if (tenantIds.Length != 1)
            return new TenantSignInContext(false, null);

        var tenantId = tenantIds[0];
        if (!tenantId.HasValue)
            return new TenantSignInContext(false, null);

        if (!Guid.TryParse(result.Uid, out var accountId))
            return new TenantSignInContext(false, null);

        var activeMembership = await (
            from membership in db.TenantMemberships.AsNoTracking()
            join tenant in db.Tenants.AsNoTracking() on membership.TenantId equals tenant.TenantId
            where membership.AccountId == accountId
                && membership.TenantId == tenantId.Value
                && membership.Status == TenantMembershipStatus.Active
                && tenant.Status == TenantStatus.Active
            select membership.MembershipId).AnyAsync(cancellationToken);

        return new TenantSignInContext(activeMembership, activeMembership ? tenantId : null);
    }
    /// <summary>Revalidates the selected role scope, account state, and security stamp immediately before issuing a session.</summary>
    public async Task<bool> IsRoleContextStillAuthorizedAsync(
        AuthResult context, CancellationToken cancellationToken = default)
    {
        if (!context.Success || !context.UsesTargetIdentity ||
            !Guid.TryParse(context.Uid, out var accountId) ||
            string.IsNullOrWhiteSpace(context.SecurityStamp))
            return false;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var account = await (
            from userAccount in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on userAccount.PersonId equals person.PersonId
            where userAccount.AccountId == accountId
            select new
            {
                userAccount.AccountStatus,
                userAccount.SecurityStamp,
                userAccount.NormalizedEmail,
                userAccount.PersonId,
                person.IsArchived
            }).SingleOrDefaultAsync(cancellationToken);

        if (account == null || account.AccountStatus != 1 || account.IsArchived ||
            !string.Equals(account.SecurityStamp, context.SecurityStamp, StringComparison.Ordinal))
            return false;

        var now = DateTime.UtcNow;
        if (context.Role == "tenantbilling")
        {
            if (!context.TenantId.HasValue || string.IsNullOrWhiteSpace(context.TenantRole)) return false;
            return await (
                from membership in db.TenantMemberships.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on membership.TenantId equals tenant.TenantId
                where membership.AccountId == accountId && membership.TenantId == context.TenantId.Value
                    && membership.Status == TenantMembershipStatus.Active && membership.Role.ToString() == context.TenantRole
                    && tenant.Status == TenantStatus.Active
                select membership.MembershipId).AnyAsync(cancellationToken);
        }

        if (context.Role == "resident")
        {
            var buildingId = context.BuildingIds.SingleOrDefault();
            var apartmentId = context.ApartmentId;
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
                return false;

            var hasActiveOccupancy = await db.ApartmentOccupancies.AsNoTracking().AnyAsync(item =>
                item.PersonId == account.PersonId
                && item.BuildingId == buildingId && item.ApartmentId == apartmentId
                && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now),
                cancellationToken);
            if (!hasActiveOccupancy) return false;

            return await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId && assignment.RoleKey == "resident"
                    && definition.IsActive && assignment.RevokedAtUtc == null
                    && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    && ((assignment.ScopeType == 1 && assignment.ScopeBuildingId == buildingId
                            && assignment.ScopeApartmentId == null) ||
                        (assignment.ScopeType == 2 && assignment.ScopeBuildingId == buildingId
                            && assignment.ScopeApartmentId == apartmentId))
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        }

        if (context.Role == "superadmin")
        {
            var email = context.Email?.Trim();
            if (!SuperAdminIdentityPolicy.IsEmailAllowed(email) ||
                !string.Equals(account.NormalizedEmail, email!.ToUpperInvariant(), StringComparison.Ordinal))
                return false;

            return await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId && assignment.RoleKey == "superadmin"
                    && definition.IsActive && assignment.ScopeType == 0
                    && assignment.ScopeBuildingId == null && assignment.ScopeApartmentId == null
                    && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        }

        if (context.Role != "admin" || context.BuildingIds.Count == 0)
            return false;

        foreach (var buildingId in context.BuildingIds.Distinct(StringComparer.Ordinal))
        {
            var hasAdminGrant = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId
                    && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                    && definition.IsActive && assignment.ScopeType == 1
                    && assignment.ScopeBuildingId == buildingId && assignment.ScopeApartmentId == null
                    && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
            if (!hasAdminGrant) return false;
        }
        return true;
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

    /// <summary>
    /// Records the last successful sign-in without the optimistic-concurrency round trip.
    /// One sign-in may run several authenticators (resident, admin, tenant) that update the
    /// same account row in parallel, and a RowVersion conflict must never reject otherwise
    /// valid credentials. Last-login tracking is best-effort telemetry.
    /// </summary>
    private static async Task SaveLastLoginAsync(
        AppDbContext db, Guid accountId, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            await db.UserAccounts
                .Where(item => item.AccountId == accountId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.LastLoginAtUtc, now),
                    cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            // Best effort only; sign-in continues with the already validated identity.
        }
    }
}
