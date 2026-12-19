using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Tenant membership authentication for the billing workspace.</summary>
public sealed partial class IdentityAccountAuthenticationService
{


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
}
