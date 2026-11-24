using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Controllers;

/// <summary>Provides permission-scoped, server-paged identity search for reusable account and person pickers.</summary>
[Authorize(Roles = "admin,superadmin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountLookupController : Controller
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public AccountLookupController(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    /// <summary>Searches people or accounts with server-side paging and caller-specific access scoping.</summary>
    /// <param name="q">A name, phone, email, or identifier fragment; at least two characters are required.</param>
    /// <param name="entity">The identity entity to search: person or account.</param>
    /// <param name="role">Optional active role filter for account searches.</param>
    /// <param name="purpose">Optional eligibility context for tenant and resident-registration workflows.</param>
    /// <param name="contextId">Optional tenant identifier used by tenant membership searches.</param>
    /// <param name="page">One-based result page.</param>
    /// <param name="pageSize">Requested page size, bounded by the server.</param>
    /// <param name="cancellationToken">Cancels the database query.</param>
    /// <returns>A JSON page of matching identities.</returns>
    [HttpGet]
    public async Task<IActionResult> Search(
        string? q,
        string entity = "account",
        string? role = "all",
        string? purpose = null,
        Guid? contextId = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();

        var term = (q ?? string.Empty).Trim();
        if (term.Length < 2) return Json(new { items = Array.Empty<object>(), page = 1, hasMore = false });

        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        term = term[..Math.Min(term.Length, 128)];

        var isSuperAdmin = User.IsInRole("superadmin");
        var buildingId = User.FindFirst("buildingId")?.Value;
        if (!isSuperAdmin && (string.IsNullOrWhiteSpace(buildingId) || !User.IsInRole("admin")))
            return Forbid();

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var now = DateTime.UtcNow;

        if (string.Equals(entity, "person", StringComparison.OrdinalIgnoreCase))
        {
            var people = db.Persons.AsNoTracking().Where(person => !person.IsArchived);
            if (!isSuperAdmin)
            {
                var scopedBuildingId = buildingId!;
                var includeHistoricalOccupancies = purpose == "resident-registration";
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
                .Select(person => new
                {
                    id = person.PersonId,
                    label = person.DisplayName,
                    detail = person.PrimaryPhone ?? person.PrimaryEmail ?? string.Empty,
                    phone = person.PrimaryPhone ?? string.Empty,
                    whatsapp = person.Whatsapp ?? string.Empty,
                    email = person.PrimaryEmail ?? string.Empty,
                    kind = "person",
                    status = "active",
                    roles = Array.Empty<string>()
                }).ToListAsync(cancellationToken);

            var hasMorePeople = rows.Count > pageSize;
            return Json(new { items = rows.Take(pageSize), page, hasMore = hasMorePeople });
        }

        if (!string.Equals(entity, "account", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { error = "Unsupported identity type." });

        var accounts =
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where !person.IsArchived
            select new { account, person };

        if (purpose is "tenant-owner" or "tenant-member")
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

        if (purpose == "tenant-member")
        {
            if (!contextId.HasValue) return BadRequest(new { error = "A tenant context is required." });
            var tenantId = contextId.Value;
            accounts = accounts.Where(item => !db.TenantMemberships.Any(membership =>
                membership.TenantId == tenantId && membership.AccountId == item.account.AccountId
                && membership.Status == BuildingManagementMvc.Data.Entities.TenantMembershipStatus.Active));
        }

        var normalizedRole = role?.Trim().ToLowerInvariant();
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

        if (!isSuperAdmin)
        {
            var scopedBuildingId = buildingId!;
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

        var results = pageRows.Select(item => new
        {
            id = item.AccountId,
            label = item.DisplayName,
            detail = string.Join(" · ", new[] { item.PrimaryPhone, item.Email }.Where(value => !string.IsNullOrWhiteSpace(value))),
            kind = "account",
            status = item.AccountStatus == 1 ? "active" : item.AccountStatus == 0 ? "pending" : "inactive",
            roles = rolesByAccount.TryGetValue(item.AccountId, out var values) ? values : Array.Empty<string>()
        });

        return Json(new { items = results, page, hasMore });
    }
}
