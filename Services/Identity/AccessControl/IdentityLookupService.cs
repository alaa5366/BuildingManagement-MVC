using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Query parameters for the permission-scoped identity lookup.</summary>
/// <param name="Term">Raw search text (name, phone, email or identifier fragment).</param>
/// <param name="Entity">The identity entity to search: person or account.</param>
/// <param name="Role">Optional active role filter for account searches.</param>
/// <param name="Purpose">Optional eligibility context for tenant and resident-registration workflows.</param>
/// <param name="ContextId">Optional tenant identifier used by tenant membership searches.</param>
/// <param name="Page">One-based result page.</param>
/// <param name="PageSize">Requested page size, bounded by the server.</param>
/// <param name="IsSuperAdmin">Whether the caller is a SuperAdmin (unscoped).</param>
/// <param name="BuildingId">The caller's building scope for non-SuperAdmins.</param>
public sealed record IdentityLookupQuery(
    string? Term,
    string Entity,
    string? Role,
    string? Purpose,
    Guid? ContextId,
    int Page,
    int PageSize,
    bool IsSuperAdmin,
    string? BuildingId);

/// <summary>One identity lookup row.</summary>
public sealed record IdentityLookupItem(
    Guid Id,
    string Label,
    string Detail,
    string Kind,
    string Status,
    string[] Roles,
    string? Phone = null,
    string? Whatsapp = null,
    string? Email = null);

/// <summary>Outcome of an identity lookup.</summary>
public enum IdentityLookupOutcome
{
    /// <summary>The search ran.</summary>
    Ok,
    /// <summary>The search term was shorter than two characters.</summary>
    EmptySearch,
    /// <summary>The requested entity type is not supported.</summary>
    UnsupportedEntity,
    /// <summary>A tenant-context search was requested without a tenant identifier.</summary>
    TenantContextRequired
}

/// <summary>One page of identity lookup results.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="Items">The rows of the requested page.</param>
/// <param name="Page">The effective page number.</param>
/// <param name="HasMore">Whether another page exists.</param>
public sealed record IdentityLookupResult(
    IdentityLookupOutcome Outcome,
    IReadOnlyList<IdentityLookupItem> Items,
    int Page,
    bool HasMore);

/// <summary>
/// Permission-scoped, server-paged identity search used by reusable account and
/// person pickers. Callers pass their resolved scope; this service does not read
/// the HTTP principal.
/// </summary>
public sealed class IdentityLookupService
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    /// <summary>Initializes a new instance of the <see cref="IdentityLookupService"/> class.</summary>
    public IdentityLookupService(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    /// <summary>Searches people or accounts with server-side paging and caller-specific access scoping.</summary>
    public async Task<IdentityLookupResult> SearchAsync(
        IdentityLookupQuery query, CancellationToken cancellationToken = default)
    {
        var term = (query.Term ?? string.Empty).Trim();
        if (term.Length < 2)
            return new(IdentityLookupOutcome.EmptySearch, Array.Empty<IdentityLookupItem>(), 1, false);

        var page = Math.Clamp(query.Page, 1, 10_000);
        var pageSize = Math.Clamp(query.PageSize, 1, 50);
        term = term[..Math.Min(term.Length, 128)];

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;

        if (string.Equals(query.Entity, "person", StringComparison.OrdinalIgnoreCase))
        {
            var people = db.Persons.AsNoTracking().Where(person => !person.IsArchived);
            if (!query.IsSuperAdmin)
            {
                var scopedBuildingId = query.BuildingId!;
                var includeHistoricalOccupancies = query.Purpose == "resident-registration";
                people = people.Where(person => db.ApartmentOccupancies.Any(occupancy =>
                    occupancy.PersonId == person.PersonId
                    && occupancy.BuildingId == scopedBuildingId
                    && (includeHistoricalOccupancies
                        || (occupancy.ValidFromUtc <= now
                            && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now)))));
            }

            if (Guid.TryParse(term, out var personId))
                people = people.Where(person => person.PersonId == personId);
            else
                people = people.Where(person =>
                    person.DisplayName.Contains(term)
                    || (person.LegalName != null && person.LegalName.Contains(term))
                    || (person.PrimaryPhone != null && person.PrimaryPhone.Contains(term))
                    || (person.PrimaryEmail != null && person.PrimaryEmail.Contains(term)));

            var rows = await people.OrderBy(person => person.DisplayName).ThenBy(person => person.PersonId)
                .Skip((page - 1) * pageSize).Take(pageSize + 1)
                .Select(person => new IdentityLookupItem(
                    person.PersonId,
                    person.DisplayName,
                    person.PrimaryPhone ?? person.PrimaryEmail ?? string.Empty,
                    "person",
                    "active",
                    Array.Empty<string>(),
                    person.PrimaryPhone ?? string.Empty,
                    person.Whatsapp ?? string.Empty,
                    person.PrimaryEmail ?? string.Empty))
                .ToListAsync(cancellationToken);

            var hasMorePeople = rows.Count > pageSize;
            return new(IdentityLookupOutcome.Ok, rows.Take(pageSize).ToList(), page, hasMorePeople);
        }

        if (!string.Equals(query.Entity, "account", StringComparison.OrdinalIgnoreCase))
            return new(IdentityLookupOutcome.UnsupportedEntity, Array.Empty<IdentityLookupItem>(), page, false);

        var accounts =
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where !person.IsArchived
            select new { account, person };

        if (query.Purpose is "tenant-owner" or "tenant-member")
        {
            accounts = accounts.Where(item =>
                item.account.AccountStatus == 1
                && !string.IsNullOrWhiteSpace(item.person.PrimaryPhone)
                && db.UserCredentials.Any(credential =>
                    credential.AccountId == item.account.AccountId
                    && credential.CredentialType == 0
                    && (credential.HashAlgorithm == "BCrypt.Net-Next" || credential.HashAlgorithm == "bcrypt-v1")
                    && credential.RevokedAtUtc == null
                    && (credential.ExpiresAtUtc == null || credential.ExpiresAtUtc > now)));
        }

        if (query.Purpose == "tenant-member")
        {
            if (!query.ContextId.HasValue)
                return new(IdentityLookupOutcome.TenantContextRequired, Array.Empty<IdentityLookupItem>(), page, false);
            var tenantId = query.ContextId.Value;
            accounts = accounts.Where(item => !db.TenantMemberships.Any(membership =>
                membership.TenantId == tenantId && membership.AccountId == item.account.AccountId
                && membership.Status == BuildingManagementMvc.Data.Entities.TenantMembershipStatus.Active));
        }

        var normalizedRole = query.Role?.Trim().ToLowerInvariant();
        if (normalizedRole is "resident" or "admin" or "building-admin" or "superadmin")
        {
            var roleKeys = normalizedRole is "admin" or "building-admin"
                ? new[] { "admin", "building-admin" }
                : new[] { normalizedRole! };
            accounts = accounts.Where(item => db.UserRoleAssignments.Any(assignment =>
                assignment.AccountId == item.account.AccountId && roleKeys.Contains(assignment.RoleKey)
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null));
        }

        if (!query.IsSuperAdmin)
        {
            var scopedBuildingId = query.BuildingId!;
            accounts = accounts.Where(item => db.UserRoleAssignments.Any(assignment =>
                assignment.AccountId == item.account.AccountId
                && assignment.ScopeBuildingId == scopedBuildingId
                && assignment.ValidFromUtc <= now
                && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                && assignment.RevokedAtUtc == null));
        }

        if (Guid.TryParse(term, out var accountId))
            accounts = accounts.Where(item => item.account.AccountId == accountId || item.person.PersonId == accountId);
        else
            accounts = accounts.Where(item =>
                item.person.DisplayName.Contains(term)
                || (item.person.LegalName != null && item.person.LegalName.Contains(term))
                || (item.person.PrimaryPhone != null && item.person.PrimaryPhone.Contains(term))
                || (item.person.PrimaryEmail != null && item.person.PrimaryEmail.Contains(term))
                || (item.account.NormalizedEmail != null && item.account.NormalizedEmail.Contains(term)));

        var accountRows = await accounts.OrderBy(item => item.person.DisplayName).ThenBy(item => item.account.AccountId)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(item => new
            {
                item.account.AccountId,
                item.person.DisplayName,
                item.person.PrimaryPhone,
                Email = item.account.NormalizedEmail ?? item.person.PrimaryEmail,
                item.account.AccountStatus
            }).ToListAsync(cancellationToken);

        var hasMore = accountRows.Count > pageSize;
        var pageRows = accountRows.Take(pageSize).ToList();
        var accountIds = pageRows.Select(item => item.AccountId).ToArray();
        var assignmentRows = accountIds.Length == 0
            ? new List<(Guid AccountId, string RoleKey)>()
            : (await db.UserRoleAssignments.AsNoTracking()
                .Where(item => accountIds.Contains(item.AccountId) && item.ValidFromUtc <= now
                    && (item.ValidToUtc == null || item.ValidToUtc > now) && item.RevokedAtUtc == null)
                .Select(item => new { item.AccountId, item.RoleKey })
                .Distinct()
                .ToListAsync(cancellationToken))
                .Select(item => (item.AccountId, item.RoleKey)).ToList();

        var rolesByAccount = assignmentRows.GroupBy(item => item.AccountId)
            .ToDictionary(group => group.Key, group => group.Select(item => item.RoleKey).OrderBy(value => value).ToArray());

        var items = pageRows.Select(item => new IdentityLookupItem(
            item.AccountId,
            item.DisplayName,
            string.Join(" · ", new[] { item.PrimaryPhone, item.Email }.Where(value => !string.IsNullOrWhiteSpace(value))),
            "account",
            item.AccountStatus == 1 ? "active" : item.AccountStatus == 0 ? "pending" : "inactive",
            rolesByAccount.TryGetValue(item.AccountId, out var values) ? values : Array.Empty<string>())).ToList();

        return new(IdentityLookupOutcome.Ok, items, page, hasMore);
    }
}
