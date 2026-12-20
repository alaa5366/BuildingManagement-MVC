using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Platform superadmin authentication against the target identity schema.</summary>
public sealed partial class IdentityAccountAuthenticationService
{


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
}
