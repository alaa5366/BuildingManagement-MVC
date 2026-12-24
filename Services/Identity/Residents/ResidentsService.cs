using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>One independently authenticated resident account provisioned by the signed Excel building-import workflow.</summary>
public sealed record ImportedResidentAccount(
    string Name,
    string Phone,
    string Pin,
    IReadOnlyCollection<string> ApartmentIds,
    bool IsBuildingAdmin);

/// <summary>Resident account operations backed exclusively by Persons, UserAccounts, credentials, roles and effective-dated occupancies.</summary>
public sealed partial class ResidentsService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IAuditLogger _audit;
    private readonly IPasswordHasher _hasher;
    private readonly ITenantMembershipProvisioner _tenantMemberships;
    private readonly ILogger<ResidentsService> _logger;

    public ResidentsService(
        IDbContextFactory<AppDbContext> factory,
        IAuditLogger audit,
        IPasswordHasher hasher,
        ITenantMembershipProvisioner tenantMemberships,
        ILogger<ResidentsService> logger)
    {
        _factory = factory;
        _audit = audit;
        _hasher = hasher;
        _tenantMemberships = tenantMemberships;
        _logger = logger;
    }

    /// <summary> Removes or revokes data through DeleteAsync. </summary>
    public async Task DeleteAsync(string id, string deletedBy)
    {
        if (!Guid.TryParse(id, out var occupancyId)) return;
        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(deletedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        var occupancy = await db.ApartmentOccupancies.SingleOrDefaultAsync(item => item.OccupancyId == occupancyId);
        if (occupancy is null) return;
        occupancy.ValidToUtc = now;
        var accountId = await db.UserAccounts.Where(item => item.PersonId == occupancy.PersonId)
            .Select(item => item.AccountId).SingleOrDefaultAsync();
        if (accountId != Guid.Empty)
        {
            var assignments = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
                && item.RoleKey == "resident" && item.ScopeBuildingId == occupancy.BuildingId
                && item.ScopeApartmentId == occupancy.ApartmentId && item.RevokedAtUtc == null).ToListAsync();
            foreach (var assignment in assignments)
            {
                assignment.RevokedAtUtc = now;
                assignment.RevokedByAccountId = actorId ?? accountId;
                assignment.RevocationReason = "Resident occupancy removed";
            }
            var revokedAssignmentIds = assignments.Select(item => item.RoleAssignmentId).ToArray();
            var hasOtherRole = await db.UserRoleAssignments.AnyAsync(item => item.AccountId == accountId
                && !revokedAssignmentIds.Contains(item.RoleAssignmentId)
                && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                && (item.ValidToUtc == null || item.ValidToUtc > now));
            if (!hasOtherRole)
            {
                var account = await db.UserAccounts.SingleAsync(item => item.AccountId == accountId);
                account.AccountStatus = 3;
                account.SecurityStamp = Guid.NewGuid().ToString("N");
            }
        }
        AddAudit(db, actorId, deletedBy, occupancy.BuildingId, occupancy.ApartmentId,
            "resident.occupancy.remove", new { occupancyId }, now);
        await db.SaveChangesAsync();
    }

    /// <summary> Gets or previews data through CountAsync. </summary>
    public async Task<int> CountAsync()
    {
        await using var db = await _factory.CreateDbContextAsync();
        var now = DateTime.UtcNow;
        return await db.ApartmentOccupancies.CountAsync(item =>
            item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now));
    }

    private async Task<int> MergeDuplicatePhoneIdentityGroupsAsync(
        AppDbContext db, DateTime now, HashSet<string> relevantPhones, bool dryRun)
    {
        if (relevantPhones.Count == 0) return 0;

        var persons = await db.Persons.Where(item => !item.IsArchived).ToListAsync();
        var accounts = await db.UserAccounts.ToListAsync();
        var assignments = await db.UserRoleAssignments.AsNoTracking().ToListAsync();
        var credentials = await db.UserCredentials.AsNoTracking().ToListAsync();
        var factors = await db.Set<UserTwoFactorSettingEntity>().AsNoTracking().ToListAsync();
        var superAdminIds = assignments.Where(item => item.RoleKey == "superadmin" && item.RevokedAtUtc == null)
            .Select(item => item.AccountId).ToHashSet();
        var superAdminPersonIds = accounts.Where(item => superAdminIds.Contains(item.AccountId))
            .Select(item => item.PersonId).ToHashSet();

        var groups = persons.Where(item => !superAdminPersonIds.Contains(item.PersonId))
            .Select(item => new { Person = item, Phone = AuthHelpers.NormalizePhone(item.PrimaryPhone) })
            .Where(item => !string.IsNullOrWhiteSpace(item.Phone) && relevantPhones.Contains(item.Phone))
            .GroupBy(item => item.Phone!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .ToList();

        var mergedPersonRows = 0;
        foreach (var group in groups)
        {
            var candidates = group.Select(item => item.Person).ToList();
            var canonicalPerson = SelectCanonicalPerson(candidates, accounts, assignments, credentials, factors, now);
            var duplicatePersons = candidates.Where(item => item.PersonId != canonicalPerson.PersonId).ToList();
            var candidatePersonIds = candidates.Select(item => item.PersonId).ToHashSet();
            var candidateAccounts = accounts.Where(item => candidatePersonIds.Contains(item.PersonId)).ToList();
            var canonicalAccount = accounts.SingleOrDefault(item => item.PersonId == canonicalPerson.PersonId);

            if (candidateAccounts.Count > 1)
            {
                var externalPairs = candidateAccounts
                    .Where(item => !string.IsNullOrWhiteSpace(item.ExternalProvider)
                        && !string.IsNullOrWhiteSpace(item.ExternalSubject))
                    .Select(item => item.ExternalProvider + "|" + item.ExternalSubject)
                    .Distinct(StringComparer.Ordinal).ToList();
                if (externalPairs.Count > 1)
                    throw new InvalidOperationException("phone-identity-merge-has-multiple-external-logins");

                var accountIds = candidateAccounts.Select(item => item.AccountId).ToHashSet();
                var legacyMaps = await db.Set<LegacyIdentityMapEntity>()
                    .Where(item => item.AccountId != null && accountIds.Contains(item.AccountId.Value))
                    .ToListAsync();

                var accountFactors = await db.Set<UserTwoFactorSettingEntity>()
                    .Where(item => accountIds.Contains(item.AccountId)).ToListAsync();
                if (accountFactors.Count(item => item.IsEnabled) > 1)
                    throw new InvalidOperationException("phone-identity-merge-has-multiple-enabled-two-factor-settings");
                if (dryRun)
                {
                    mergedPersonRows += duplicatePersons.Count;
                    continue;
                }

                var preferences = await db.Set<UserPreferenceEntity>()
                    .Where(item => accountIds.Contains(item.AccountId)).ToListAsync();
                foreach (var preferenceGroup in preferences.GroupBy(item => item.PreferenceKey))
                {
                    var keep = preferenceGroup.FirstOrDefault(item => item.AccountId == canonicalAccount!.AccountId)
                        ?? preferenceGroup.OrderByDescending(item => item.UpdatedAtUtc).First();
                    foreach (var duplicate in preferenceGroup.Where(item => item.PreferenceId != keep.PreferenceId))
                        db.Remove(duplicate);
                    keep.AccountId = canonicalAccount!.AccountId;
                }

                var enabledFactor = accountFactors.SingleOrDefault(item => item.IsEnabled);
                var keepFactor = enabledFactor
                    ?? accountFactors.FirstOrDefault(item => item.AccountId == canonicalAccount!.AccountId)
                    ?? accountFactors.OrderByDescending(item => item.UpdatedAtUtc).FirstOrDefault();
                foreach (var duplicate in accountFactors.Where(item =>
                    keepFactor == null || item.AccountId != keepFactor.AccountId))
                    db.Remove(duplicate);
                if (keepFactor != null)
                    keepFactor.AccountId = canonicalAccount!.AccountId;

                if (legacyMaps.Count > 1)
                {
                    var keepMap = legacyMaps.FirstOrDefault(item => item.AccountId == canonicalAccount!.AccountId)
                        ?? legacyMaps.OrderByDescending(item => item.MappingStatus == (byte)LegacyIdentityMappingStatus.Linked
                            || item.MappingStatus == (byte)LegacyIdentityMappingStatus.Separate).First();
                    foreach (var duplicateMap in legacyMaps.Where(item =>
                        item.LegacyIdentityMapId != keepMap.LegacyIdentityMapId))
                    {
                        duplicateMap.MappingStatus = (byte)LegacyIdentityMappingStatus.ManualReview;
                        duplicateMap.PersonId = null;
                        duplicateMap.AccountId = null;
                        duplicateMap.ReviewedAtUtc = null;
                        duplicateMap.ReviewedByAccountId = null;
                        duplicateMap.ReviewReason = "Source identity retained for manual review after shared-phone account consolidation.";
                    }
                }

                var preferredAccount = candidateAccounts
                    .OrderByDescending(item => item.AccountStatus == 1)
                    .ThenByDescending(item => item.LastLoginAtUtc)
                    .First();
                canonicalAccount!.AccountStatus = candidateAccounts.Any(item => item.AccountStatus == 1) ? (byte)1
                    : candidateAccounts.Any(item => item.AccountStatus == 0) ? (byte)0
                    : candidateAccounts.Any(item => item.AccountStatus == 2) ? (byte)2 : (byte)3;
                canonicalAccount.MustChangePin = candidateAccounts.Any(item => item.MustChangePin);
                canonicalAccount.NormalizedEmail ??= candidateAccounts
                    .Select(item => item.NormalizedEmail).FirstOrDefault(item => !string.IsNullOrWhiteSpace(item));
                if (canonicalAccount.ExternalProvider is null && externalPairs.Count == 1)
                {
                    canonicalAccount.ExternalProvider = preferredAccount.ExternalProvider;
                    canonicalAccount.ExternalSubject = preferredAccount.ExternalSubject;
                }
                canonicalAccount.LastLoginAtUtc = candidateAccounts
                    .Where(item => item.LastLoginAtUtc != null).Select(item => item.LastLoginAtUtc)
                    .OrderByDescending(item => item).FirstOrDefault();
                canonicalAccount.CreatedAtUtc = candidateAccounts.Min(item => item.CreatedAtUtc);
                canonicalAccount.SecurityStamp = Guid.NewGuid().ToString("N");

                if (!dryRun)
                {
                    await db.SaveChangesAsync();
                    foreach (var duplicateAccount in candidateAccounts.Where(item =>
                        item.AccountId != canonicalAccount.AccountId))
                    {
                        await RepointSqlReferencesAsync(db, "dbo.UserAccounts", "AccountId",
                            duplicateAccount.AccountId, canonicalAccount.AccountId);
                        await db.Database.ExecuteSqlRawAsync(
                            "UPDATE [dbo].[AuditEvents] SET [ActorAccountId] = {0} WHERE [ActorAccountId] = {1}",
                            canonicalAccount.AccountId, duplicateAccount.AccountId);
                    }
                    db.UserAccounts.RemoveRange(candidateAccounts.Where(item =>
                        item.AccountId != canonicalAccount.AccountId));
                    await db.SaveChangesAsync();
                }
            }
            if (dryRun)
            {
                mergedPersonRows += duplicatePersons.Count;
                continue;
            }

            foreach (var duplicatePerson in duplicatePersons)
            {
                if (string.IsNullOrWhiteSpace(canonicalPerson.PrimaryEmail))
                    canonicalPerson.PrimaryEmail = duplicatePerson.PrimaryEmail;
                if (string.IsNullOrWhiteSpace(canonicalPerson.Whatsapp))
                    canonicalPerson.Whatsapp = duplicatePerson.Whatsapp;
                if (string.IsNullOrWhiteSpace(canonicalPerson.PhotoUrl))
                    canonicalPerson.PhotoUrl = duplicatePerson.PhotoUrl;
            }
            canonicalPerson.PrimaryPhone = AuthHelpers.NormalizePhone(canonicalPerson.PrimaryPhone)
                ?? group.Key;
            canonicalPerson.UpdatedAtUtc = now;

            if (!dryRun)
            {
                foreach (var duplicatePerson in duplicatePersons)
                    await RepointSqlReferencesAsync(db, "dbo.Persons", "PersonId",
                        duplicatePerson.PersonId, canonicalPerson.PersonId);
                db.Persons.RemoveRange(duplicatePersons);
                await db.SaveChangesAsync();
            }

            mergedPersonRows += duplicatePersons.Count;
        }

        return mergedPersonRows;
    }

    private static PersonEntity SelectCanonicalPerson(
        IReadOnlyCollection<PersonEntity> candidates,
        IReadOnlyCollection<UserAccountEntity> accounts,
        IReadOnlyCollection<UserRoleAssignmentEntity> assignments,
        IReadOnlyCollection<UserCredentialEntity> credentials,
        IReadOnlyCollection<UserTwoFactorSettingEntity> factors,
        DateTime now)
    {
        var activeAssignments = assignments.Where(item => item.RevokedAtUtc == null
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)).ToList();
        return candidates
            .OrderByDescending(person => factors.Any(item =>
                accounts.Any(account => account.PersonId == person.PersonId && account.AccountId == item.AccountId)
                && item.IsEnabled))
            .ThenByDescending(person => accounts.Any(account => account.PersonId == person.PersonId))
            .ThenByDescending(person => activeAssignments.Count(item =>
                accounts.Any(account => account.PersonId == person.PersonId && account.AccountId == item.AccountId)
                && item.RoleKey == "resident" && item.ScopeType == 2))
            .ThenByDescending(person => activeAssignments.Count(item =>
                accounts.Any(account => account.PersonId == person.PersonId && account.AccountId == item.AccountId)
                && (item.RoleKey == "admin" || item.RoleKey == "building-admin")))
            .ThenByDescending(person => accounts.Any(account =>
                account.PersonId == person.PersonId && account.AccountStatus == 1))
            .ThenByDescending(person => credentials.Count(item =>
                accounts.Any(account => account.PersonId == person.PersonId && account.AccountId == item.AccountId)
                && item.CredentialType == 0 && item.RevokedAtUtc == null
                && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now)))
            .ThenByDescending(person => accounts.Where(account => account.PersonId == person.PersonId)
                .Select(account => account.LastLoginAtUtc).Max())
            .ThenBy(person => person.CreatedAtUtc)
            .ThenBy(person => person.PersonId)
            .First();
    }

    private static void SimulateDuplicatePhoneMerges(
        List<PersonEntity> persons,
        List<UserAccountEntity> accounts,
        List<UserCredentialEntity> credentials,
        List<UserRoleAssignmentEntity> assignments,
        List<ApartmentOccupancyEntity> occupancies,
        IReadOnlyCollection<UserTwoFactorSettingEntity> factors,
        HashSet<string> relevantPhones,
        DateTime now)
    {
        var superAdminIds = assignments.Where(item => item.RoleKey == "superadmin" && item.RevokedAtUtc == null)
            .Select(item => item.AccountId).ToHashSet();
        var superAdminPersonIds = accounts.Where(item => superAdminIds.Contains(item.AccountId))
            .Select(item => item.PersonId).ToHashSet();
        var groups = persons.Where(item => !superAdminPersonIds.Contains(item.PersonId))
            .Select(item => new { Person = item, Phone = AuthHelpers.NormalizePhone(item.PrimaryPhone) })
            .Where(item => !string.IsNullOrWhiteSpace(item.Phone) && relevantPhones.Contains(item.Phone))
            .GroupBy(item => item.Phone!, StringComparer.Ordinal)
            .Where(group => group.Count() > 1).ToList();

        foreach (var group in groups)
        {
            var candidates = group.Select(item => item.Person).ToList();
            var canonical = SelectCanonicalPerson(candidates, accounts, assignments, credentials, factors, now);
            var personIds = candidates.Select(item => item.PersonId).ToHashSet();
            var candidateAccounts = accounts.Where(item => personIds.Contains(item.PersonId)).ToList();
            var canonicalAccount = accounts.SingleOrDefault(item => item.PersonId == canonical.PersonId);
            if (canonicalAccount != null && candidateAccounts.Count > 1)
            {
                canonicalAccount.AccountStatus = candidateAccounts.Any(item => item.AccountStatus == 1) ? (byte)1
                    : candidateAccounts.Any(item => item.AccountStatus == 0) ? (byte)0
                    : candidateAccounts.Any(item => item.AccountStatus == 2) ? (byte)2 : (byte)3;
                canonicalAccount.MustChangePin = candidateAccounts.Any(item => item.MustChangePin);
                var sourceAccountIds = candidateAccounts.Select(item => item.AccountId).ToHashSet();
                foreach (var credential in credentials.Where(item => sourceAccountIds.Contains(item.AccountId)))
                    credential.AccountId = canonicalAccount.AccountId;
                foreach (var assignment in assignments.Where(item => sourceAccountIds.Contains(item.AccountId)))
                {
                    assignment.AccountId = canonicalAccount.AccountId;
                    if (assignment.GrantedByAccountId.HasValue && sourceAccountIds.Contains(assignment.GrantedByAccountId.Value))
                        assignment.GrantedByAccountId = canonicalAccount.AccountId;
                    if (assignment.RevokedByAccountId.HasValue && sourceAccountIds.Contains(assignment.RevokedByAccountId.Value))
                        assignment.RevokedByAccountId = canonicalAccount.AccountId;
                }
                accounts.RemoveAll(item => item.AccountId != canonicalAccount.AccountId
                    && sourceAccountIds.Contains(item.AccountId));
            }

            var duplicatePersonIds = personIds.Where(item => item != canonical.PersonId).ToHashSet();
            foreach (var occupancy in occupancies.Where(item => duplicatePersonIds.Contains(item.PersonId)))
                occupancy.PersonId = canonical.PersonId;
            persons.RemoveAll(item => duplicatePersonIds.Contains(item.PersonId));
        }
    }

    private static Task<int> RepointSqlReferencesAsync(
        AppDbContext db, string principalTable, string principalKeyColumn, Guid sourceId, Guid targetId)
    {
        var sql = $@"
DECLARE @target uniqueidentifier = {{0}};
DECLARE @source uniqueidentifier = {{1}};
DECLARE @statement nvarchar(max) = N'';
SELECT @statement = @statement
    + N'UPDATE ' + QUOTENAME(OBJECT_SCHEMA_NAME(fkc.parent_object_id))
    + N'.' + QUOTENAME(OBJECT_NAME(fkc.parent_object_id))
    + N' SET ' + QUOTENAME(dependentColumn.name) + N' = @target WHERE '
    + QUOTENAME(dependentColumn.name) + N' = @source;'
FROM sys.foreign_key_columns fkc
INNER JOIN sys.columns dependentColumn
    ON dependentColumn.object_id = fkc.parent_object_id
    AND dependentColumn.column_id = fkc.parent_column_id
INNER JOIN sys.columns principalColumn
    ON principalColumn.object_id = fkc.referenced_object_id
    AND principalColumn.column_id = fkc.referenced_column_id
WHERE fkc.referenced_object_id = OBJECT_ID(@principalTable)
    AND principalColumn.name = @principalKeyColumn;
EXEC sys.sp_executesql @statement,
    N'@target uniqueidentifier, @source uniqueidentifier',
    @target = @target, @source = @source;";
        return db.Database.ExecuteSqlRawAsync(sql,
            targetId, sourceId,
            new Microsoft.Data.SqlClient.SqlParameter("@principalTable", principalTable),
            new Microsoft.Data.SqlClient.SqlParameter("@principalKeyColumn", principalKeyColumn));
    }

    private static string NormalizePersonName(string? value) =>
        (value ?? string.Empty).Trim().Normalize(System.Text.NormalizationForm.FormKC).ToUpperInvariant();

    private static ResidentEntity Map(
        ApartmentOccupancyEntity occupancy, PersonEntity person, UserAccountEntity? account,
        IReadOnlyCollection<UserRoleAssignmentEntity> assignments, DateTime now)
    {
        var activeAssignment = account is null ? null : assignments.FirstOrDefault(item =>
            item.AccountId == account.AccountId && item.ScopeBuildingId == occupancy.BuildingId
            && (item.ScopeType == 1 || item.ScopeApartmentId == occupancy.ApartmentId));
        var active = account?.AccountStatus == 1 && activeAssignment is not null
            && occupancy.ValidFromUtc <= now && (occupancy.ValidToUtc == null || occupancy.ValidToUtc > now);
        return new ResidentEntity
        {
            Id = occupancy.OccupancyId.ToString("D"),
            Uid = account?.AccountId.ToString("D") ?? "",
            AccountStatus = account?.AccountStatus,
            BuildingId = occupancy.BuildingId,
            ApartmentId = occupancy.ApartmentId,
            Name = person.DisplayName,
            Phone = person.PrimaryPhone ?? "",
            Whatsapp = person.Whatsapp ?? "",
            Email = person.PrimaryEmail ?? "",
            PinHash = "",
            IsPrimary = occupancy.IsPrimary,
            IsOwner = occupancy.OccupancyType == 1,
            IsActive = active,
            IsDisabled = !active,
            DisabledReason = active ? "" : activeAssignment?.RevocationReason ?? "Access is not active",
            CreatedAt = occupancy.RecordedAtUtc,
            CreatedBy = occupancy.RecordedByAccountId?.ToString("D") ?? "system",
            UpdatedAt = person.UpdatedAtUtc,
            UpdatedBy = null
        };
    }

    private static void AddAudit(AppDbContext db, Guid? actorId, string? actorReference,
        string buildingId, string apartmentId, string eventType, object details, DateTime now)
    {
        db.AuditEvents.Add(new AuditEventEntity
        {
            AuditEventId = Guid.NewGuid(), OccurredAtUtc = now, ActorAccountId = actorId,
            ActorReference = actorReference, BuildingId = buildingId, EventCategory = "ResidentManagement",
            EventType = eventType, ResourceType = "ApartmentOccupancy", ResourceReference = apartmentId,
            Outcome = 0, SafeDetailsJson = System.Text.Json.JsonSerializer.Serialize(details)
        });
    }
}
