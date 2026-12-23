using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Identity inventory queries.</summary>
public sealed partial class IdentityGovernanceService
{

    /// <summary>Loads the identity governance page, including identity, access and security inventory.</summary>
    public Task<IdentityGovernancePage> GetPageAsync(CancellationToken ct = default)
        => GetPageAsync(null, ct);

    /// <summary>Loads identity governance records filtered by an optional person, phone, building, apartment or role search term.</summary>
    public async Task<IdentityGovernancePage> GetPageAsync(string? searchTerm, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        searchTerm = string.IsNullOrWhiteSpace(searchTerm) ? null : searchTerm.Trim();
        var hasSearch = searchTerm != null;
        var searchText = searchTerm ?? string.Empty;
        var phoneSearchTerm = hasSearch && searchText.Any(char.IsDigit)
            ? AuthHelpers.NormalizePhone(searchText)
            : null;
        var page = new IdentityGovernancePage
        {
            PersonCount = await db.Persons.CountAsync(ct),
            AccountCount = await db.UserAccounts.CountAsync(ct),
            ActiveOccupancyCount = await db.ApartmentOccupancies.CountAsync(x => x.ValidFromUtc <= now && (x.ValidToUtc == null || x.ValidToUtc > now), ct),
            ActiveRoleAssignmentCount = await db.UserRoleAssignments.CountAsync(x => x.ValidFromUtc <= now && (x.ValidToUtc == null || x.ValidToUtc > now) && x.RevokedAtUtc == null, ct),
            PendingPhoneChangeCount = await db.PersonPhoneChangeRequests.CountAsync(x => x.Status == 0, ct),
            SearchTerm = searchTerm ?? ""
        };

        page.Persons = await (from p in db.Persons.AsNoTracking()
                              join a in db.UserAccounts.AsNoTracking() on p.PersonId equals a.PersonId into accounts
                              from a in accounts.DefaultIfEmpty()
                              where !hasSearch || p.DisplayName.Contains(searchText)
                                  || (p.LegalName != null && p.LegalName.Contains(searchText))
                                  || (p.PrimaryPhone != null && p.PrimaryPhone.Contains(searchText))
                                  || (phoneSearchTerm != null && p.PrimaryPhone != null && p.PrimaryPhone.Contains(phoneSearchTerm))
                                  || (p.PrimaryEmail != null && p.PrimaryEmail.Contains(searchText))
                              orderby p.DisplayName, p.PersonId
                              select new IdentityGovernancePersonRow
                              {
                                  PersonId = p.PersonId, DisplayName = p.DisplayName, LegalName = p.LegalName,
                                  Phone = p.PrimaryPhone, Email = p.PrimaryEmail, IsArchived = p.IsArchived,
                                  AccountId = a == null ? null : a.AccountId, AccountStatus = a == null ? null : a.AccountStatus,
                                  ActiveOccupancies = db.ApartmentOccupancies.Count(o => o.PersonId == p.PersonId && o.ValidFromUtc <= now && (o.ValidToUtc == null || o.ValidToUtc > now)),
                                  ActiveRoles = a == null ? 0 : db.UserRoleAssignments.Count(r => r.AccountId == a.AccountId && r.ValidFromUtc <= now && (r.ValidToUtc == null || r.ValidToUtc > now) && r.RevokedAtUtc == null)
                              }).Take(200).ToListAsync(ct);

        page.Accounts = await (from a in db.UserAccounts.AsNoTracking()
                               join p in db.Persons.AsNoTracking() on a.PersonId equals p.PersonId
                               where !hasSearch || p.DisplayName.Contains(searchText)
                                   || (p.PrimaryPhone != null && p.PrimaryPhone.Contains(searchText))
                                   || (phoneSearchTerm != null && p.PrimaryPhone != null && p.PrimaryPhone.Contains(phoneSearchTerm))
                                   || (p.PrimaryEmail != null && p.PrimaryEmail.Contains(searchText))
                               orderby p.DisplayName
                               select new IdentityGovernanceAccountRow
                               {
                                   AccountId = a.AccountId, PersonId = p.PersonId, PersonName = p.DisplayName,
                                   Status = a.AccountStatus, MustChangePin = a.MustChangePin, LastLoginAtUtc = a.LastLoginAtUtc,
                                   ActiveCredentials = db.UserCredentials.Count(c => c.AccountId == a.AccountId && c.RevokedAtUtc == null && (c.ExpiresAtUtc == null || c.ExpiresAtUtc > now)),
                                   TwoFactorEnabled = db.UserTwoFactorSettings.Any(t => t.AccountId == a.AccountId && t.IsEnabled),
                                   UnusedRecoveryCodes = db.UserRecoveryCodes.Count(c => c.AccountId == a.AccountId && c.UsedAtUtc == null),
                                   PreferenceCount = db.UserPreferences.Count(pf => pf.AccountId == a.AccountId)
                               }).Take(200).ToListAsync(ct);

        page.Security = await (from a in db.UserAccounts.AsNoTracking()
                               join p in db.Persons.AsNoTracking() on a.PersonId equals p.PersonId
                               where !hasSearch || p.DisplayName.Contains(searchText)
                                   || (p.PrimaryPhone != null && p.PrimaryPhone.Contains(searchText))
                                   || (phoneSearchTerm != null && p.PrimaryPhone != null && p.PrimaryPhone.Contains(phoneSearchTerm))
                                   || (p.PrimaryEmail != null && p.PrimaryEmail.Contains(searchText))
                               orderby p.DisplayName
                               select new IdentityGovernanceSecurityRow
                               {
                                   AccountId = a.AccountId, PersonName = p.DisplayName,
                                   CredentialCount = db.UserCredentials.Count(c => c.AccountId == a.AccountId),
                                   ActiveCredentialCount = db.UserCredentials.Count(c => c.AccountId == a.AccountId && c.RevokedAtUtc == null && (c.ExpiresAtUtc == null || c.ExpiresAtUtc > now)),
                                   TwoFactorEnabled = db.UserTwoFactorSettings.Any(t => t.AccountId == a.AccountId && t.IsEnabled),
                                   RecoveryCodeCount = db.UserRecoveryCodes.Count(c => c.AccountId == a.AccountId),
                                   UnusedRecoveryCodeCount = db.UserRecoveryCodes.Count(c => c.AccountId == a.AccountId && c.UsedAtUtc == null)
                               }).Take(200).ToListAsync(ct);

        page.Occupancies = await (from o in db.ApartmentOccupancies.AsNoTracking()
                                  join p in db.Persons.AsNoTracking() on o.PersonId equals p.PersonId
                                  join b in db.Buildings.AsNoTracking() on o.BuildingId equals b.Id
                                  join apartment in db.Apartments.AsNoTracking() on o.ApartmentId equals apartment.Id
                                  where !hasSearch || p.DisplayName.Contains(searchText)
                                      || (p.PrimaryPhone != null && p.PrimaryPhone.Contains(searchText))
                                      || (phoneSearchTerm != null && p.PrimaryPhone != null && p.PrimaryPhone.Contains(phoneSearchTerm))
                                      || b.Name.Contains(searchText) || b.BuildingNumber.Contains(searchText)
                                      || apartment.Number.ToString().Contains(searchText)
                                      || o.BuildingId.Contains(searchText) || o.ApartmentId.Contains(searchText)
                                  orderby o.ValidToUtc == null descending, o.ValidFromUtc descending
                                  select new IdentityGovernanceOccupancyRow
                                  {
                                      OccupancyId = o.OccupancyId, PersonId = o.PersonId, PersonName = p.DisplayName,
                                      BuildingId = o.BuildingId, BuildingName = b.Name,
                                      ApartmentId = o.ApartmentId, ApartmentNumber = apartment.Number.ToString(),
                                      OccupancyType = o.OccupancyType,
                                      IsPrimary = o.IsPrimary, ValidFromUtc = o.ValidFromUtc, ValidToUtc = o.ValidToUtc,
                                      IsCurrent = o.ValidFromUtc <= now && (o.ValidToUtc == null || o.ValidToUtc > now)
                                  }).Take(300).ToListAsync(ct);

        page.RoleAssignments = await (from r in db.UserRoleAssignments.AsNoTracking()
                                      join a in db.UserAccounts.AsNoTracking() on r.AccountId equals a.AccountId
                                      join p in db.Persons.AsNoTracking() on a.PersonId equals p.PersonId
                                      join b in db.Buildings.AsNoTracking() on r.ScopeBuildingId equals b.Id into buildings
                                      from b in buildings.DefaultIfEmpty()
                                      join apartment in db.Apartments.AsNoTracking() on r.ScopeApartmentId equals apartment.Id into apartments
                                      from apartment in apartments.DefaultIfEmpty()
                                      where !hasSearch || p.DisplayName.Contains(searchText)
                                          || (p.PrimaryPhone != null && p.PrimaryPhone!.Contains(searchText))
                                          || (phoneSearchTerm != null && p.PrimaryPhone != null && p.PrimaryPhone!.Contains(phoneSearchTerm))
                                          || r.RoleKey.Contains(searchText)
                                          || (r.ScopeBuildingId != null && r.ScopeBuildingId!.Contains(searchText))
                                          || (r.ScopeApartmentId != null && r.ScopeApartmentId!.Contains(searchText))
                                          || (b != null && (b.Name.Contains(searchText) || b.BuildingNumber.Contains(searchText)))
                                          || (apartment != null && apartment.Number.ToString().Contains(searchText))
                                      orderby r.RevokedAtUtc == null descending, r.GrantedAtUtc descending
                                      select new IdentityGovernanceRoleRow
                                      {
                                          AssignmentId = r.RoleAssignmentId, AccountId = r.AccountId, PersonName = p.DisplayName,
                                          RoleKey = r.RoleKey, ScopeType = r.ScopeType, BuildingId = r.ScopeBuildingId,
                                          BuildingName = b == null ? r.ScopeBuildingId : b.Name,
                                          ApartmentId = r.ScopeApartmentId,
                                          ApartmentNumber = apartment == null ? r.ScopeApartmentId : apartment.Number.ToString(),
                                          ValidFromUtc = r.ValidFromUtc,
                                          ValidToUtc = r.ValidToUtc, RevokedAtUtc = r.RevokedAtUtc, GrantReason = r.GrantReason
                                      }).Take(300).ToListAsync(ct);

        page.RoleCatalog = await db.RoleDefinitions.AsNoTracking().OrderBy(x => x.RoleKey)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.RoleKey, Title = x.DisplayName, Detail = x.IsSystemRole ? "System role" : "Custom role", Status = x.IsActive ? "Active" : "Inactive" }).ToListAsync(ct);
        page.PermissionCatalog = await db.RolePermissions.AsNoTracking().OrderBy(x => x.RoleKey).ThenBy(x => x.PermissionKey)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.RoleKey + " / " + x.PermissionKey, Title = x.PermissionKey, Detail = x.RoleKey, Status = x.Effect == 1 ? "Allow" : "Deny" }).Take(500).ToListAsync(ct);
        page.PermissionOverrides = await db.AccountPermissionOverrides.AsNoTracking().OrderByDescending(x => x.GrantedAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.OverrideId.ToString(), Title = x.PermissionKey, Detail = "Account " + x.AccountId + " | scope " + x.ScopeType + " | " + (x.ScopeBuildingId ?? "-") + " / " + (x.ScopeApartmentId ?? "-"), Status = x.RevokedAtUtc == null ? "Active" : "Revoked" }).Take(200).ToListAsync(ct);
        page.ApartmentAccessGrants = await db.ApartmentAccessGrants.AsNoTracking().OrderByDescending(x => x.GrantedAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.GrantId.ToString(), Title = x.GrantType.ToString(), Detail = x.PersonId + " | " + x.BuildingId + " / " + x.ApartmentId + " | " + x.Reason, Status = x.RevokedAtUtc == null ? "Active" : "Revoked" }).Take(200).ToListAsync(ct);
        page.OwnershipRecords = await db.ApartmentOwnerships.AsNoTracking().OrderByDescending(x => x.RecordedAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.OwnershipId.ToString(), Title = x.PersonId.ToString(), Detail = x.BuildingId + " / " + x.ApartmentId + " | " + x.OwnershipSharePercent + "% | " + x.EvidenceReference, Status = x.ValidToUtc == null ? "Open period" : "Historical" }).Take(200).ToListAsync(ct);
        page.LegacyMappings = await db.LegacyIdentityMaps.AsNoTracking().OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.LegacyIdentityMapId.ToString(), Title = x.SourceSystem + " / " + x.SourceTable, Detail = x.SourceKey + " | Person " + (x.PersonId == null ? "unresolved" : x.PersonId.ToString()) + " | Account " + (x.AccountId == null ? "unresolved" : x.AccountId.ToString()), Status = x.MappingStatus.ToString() }).Take(200).ToListAsync(ct);
        page.PhoneChangeRequests = await db.PersonPhoneChangeRequests.AsNoTracking().OrderByDescending(x => x.RequestedAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.RequestId.ToString(), Title = x.RequestedPhone, Detail = x.PreviousPhone + " | " + x.BuildingId + " / " + x.ApartmentId, Status = x.Status.ToString() }).Take(200).ToListAsync(ct);
        page.PresenceSessions = await db.PresenceSessions.AsNoTracking().OrderByDescending(x => x.LastSeenAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.PresenceSessionId.ToString(), Title = x.AccountId == null ? "Legacy / unknown account" : x.AccountId.ToString()!, Detail = (x.BuildingId ?? "-") + " / " + (x.ApartmentId ?? "-") + " | last seen " + x.LastSeenAtUtc.ToString(), Status = x.Status.ToString() }).Take(200).ToListAsync(ct);
        page.AuditEvents = await db.AuditEvents.AsNoTracking().OrderByDescending(x => x.OccurredAtUtc)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.AuditEventId.ToString(), Title = x.EventType, Detail = (x.ResourceType ?? "-") + " / " + (x.ResourceReference ?? "-") + " | actor " + (x.ActorReference ?? "-") + " | " + x.OccurredAtUtc.ToString(), Status = x.Outcome.ToString() }).Take(200).ToListAsync(ct);
        page.Buildings = await db.Buildings.AsNoTracking().OrderBy(x => x.BuildingNumber)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.Id, Title = x.BuildingNumber, Detail = x.Name, Status = "Active" }).ToListAsync(ct);
        page.Apartments = await db.Apartments.AsNoTracking().OrderBy(x => x.BuildingId).ThenBy(x => x.Number)
            .Select(x => new IdentityGovernanceCatalogRow { Key = x.BuildingId + "|" + x.Id, Title = x.Number.ToString(), Detail = x.BuildingId, Status = "Active" }).Take(500).ToListAsync(ct);
        return page;
    }
}
