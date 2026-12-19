using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Legacy apartment-to-identity migration.</summary>
public sealed partial class ResidentsService
{

    /// <summary>
    /// Rebuilds canonical apartment occupancy and resident-role links from the legacy apartment owner/contact fields.
    /// Shared normalized phones resolve to one Person and one UserAccount, while every apartment keeps its own occupancy scope.
    /// </summary>
    public async Task<MigrationResult> MigrateFromApartmentsAsync(
        string? buildingId, bool dryRun, string? actorId = null)
    {
        var timer = System.Diagnostics.Stopwatch.StartNew();
        var result = new MigrationResult();
        var now = DateTime.UtcNow;
        var parsedActorId = Guid.TryParse(actorId, out var parsed) ? parsed : (Guid?)null;

        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = dryRun
            ? null
            : await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        if (!string.IsNullOrWhiteSpace(buildingId)
            && !await db.Buildings.AnyAsync(item => item.Id == buildingId))
            throw new InvalidOperationException("migration-building-not-found");

        var apartments = await db.Apartments.AsNoTracking()
            .Where(item => string.IsNullOrWhiteSpace(buildingId) || item.BuildingId == buildingId)
            .OrderBy(item => item.BuildingId).ThenBy(item => item.Number).ThenBy(item => item.Id)
            .ToListAsync();
        result.BuildingsScanned = apartments.Select(item => item.BuildingId)
            .Distinct(StringComparer.Ordinal).Count();

        var sourceRows = apartments
            .Where(item => !string.IsNullOrWhiteSpace(item.Owner))
            .ToList();
        result.EntriesFound = sourceRows.Count;
        var relevantPhones = sourceRows.Select(item => AuthHelpers.NormalizePhone(item.Phone))
            .Where(item => !string.IsNullOrWhiteSpace(item)).ToHashSet(StringComparer.Ordinal);
        var mergedPersonRows = await MergeDuplicatePhoneIdentityGroupsAsync(db, now, relevantPhones, dryRun);
        if (!dryRun && mergedPersonRows > 0)
            db.ChangeTracker.Clear();

        var persons = await db.Persons.Where(item => !item.IsArchived).ToListAsync();
        var accounts = await db.UserAccounts.ToListAsync();
        var credentials = await db.UserCredentials.ToListAsync();
        var occupancies = await db.ApartmentOccupancies.ToListAsync();
        var assignments = await db.UserRoleAssignments.ToListAsync();
        var twoFactorSettings = await db.Set<UserTwoFactorSettingEntity>().AsNoTracking().ToListAsync();
        if (dryRun && mergedPersonRows > 0)
            SimulateDuplicatePhoneMerges(persons, accounts, credentials, assignments, occupancies,
                twoFactorSettings, relevantPhones, now);

        var accountsWithPreexistingCredentials = credentials
            .Where(item => item.CredentialType == 0 && item.RevokedAtUtc == null
                && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now))
            .Select(item => item.AccountId).ToHashSet();
        var superAdminAccountIds = assignments.Where(item => item.RoleKey == "superadmin"
                && item.RevokedAtUtc == null)
            .Select(item => item.AccountId).ToHashSet();
        var superAdminPersonIds = accounts.Where(item => superAdminAccountIds.Contains(item.AccountId))
            .Select(item => item.PersonId).ToHashSet();

        var residentRole = await db.RoleDefinitions.SingleOrDefaultAsync(item => item.RoleKey == "resident");
        if (residentRole is null)
        {
            residentRole = new RoleDefinitionEntity
            {
                RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true
            };
            db.RoleDefinitions.Add(residentRole);
        }
        else if (!residentRole.IsActive)
        {
            throw new InvalidOperationException("resident-role-inactive");
        }

        var changed = false;
        foreach (var apartment in sourceRows)
        {
            var entryChanged = false;
            try
            {
                var normalizedPhone = AuthHelpers.NormalizePhone(apartment.Phone);
                var normalizedName = NormalizePersonName(apartment.Owner);
                var activeOccupancies = occupancies.Where(item =>
                    item.BuildingId == apartment.BuildingId && item.ApartmentId == apartment.Id
                    && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now))
                    .ToList();

                if (activeOccupancies.Count > 1)
                {
                    result.EntriesFailed++;
                    result.Errors.Add($"Apartment {apartment.BuildingId}/{apartment.Id}: multiple active occupancy records require review.");
                    continue;
                }

                PersonEntity? person = null;
                if (activeOccupancies.Count == 1)
                {
                    person = persons.SingleOrDefault(item => item.PersonId == activeOccupancies[0].PersonId);
                    if (person is null)
                    {
                        result.EntriesFailed++;
                        result.Errors.Add($"Apartment {apartment.BuildingId}/{apartment.Id}: linked person record is unavailable.");
                        continue;
                    }
                }
                else
                {
                    if (!string.IsNullOrWhiteSpace(normalizedPhone))
                    {
                        var phoneMatches = persons.Where(item => !superAdminPersonIds.Contains(item.PersonId)
                            && string.Equals(AuthHelpers.NormalizePhone(item.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
                            .ToList();
                        if (phoneMatches.Count == 1)
                            person = phoneMatches[0];
                        else if (phoneMatches.Count > 1)
                            person = SelectCanonicalPerson(phoneMatches, accounts, assignments, credentials, twoFactorSettings, now);
                    }
                    else
                    {
                        var nameMatches = persons.Where(item => !superAdminPersonIds.Contains(item.PersonId)
                            && NormalizePersonName(item.DisplayName) == normalizedName).ToList();
                        if (nameMatches.Count == 1) person = nameMatches[0];
                        else if (nameMatches.Count > 1)
                        {
                            result.EntriesFailed++;
                            result.Errors.Add($"Apartment {apartment.BuildingId}/{apartment.Id}: owner name is not unique and phone is missing.");
                            continue;
                        }
                    }

                    if (person is null)
                    {
                        person = new PersonEntity
                        {
                            PersonId = Guid.NewGuid(),
                            DisplayName = apartment.Owner.Trim(),
                            PrimaryPhone = string.IsNullOrWhiteSpace(normalizedPhone) ? null : normalizedPhone,
                            Whatsapp = string.IsNullOrWhiteSpace(normalizedPhone) ? null : normalizedPhone,
                            PrimaryEmail = string.IsNullOrWhiteSpace(apartment.Email) ? null : apartment.Email.Trim(),
                            CreatedAtUtc = now
                        };
                        persons.Add(person);
                        db.Persons.Add(person);
                        entryChanged = true;
                    }
                }

                if (string.IsNullOrWhiteSpace(person.DisplayName) && !string.IsNullOrWhiteSpace(apartment.Owner))
                {
                    person.DisplayName = apartment.Owner.Trim();
                    entryChanged = true;
                }
                if (string.IsNullOrWhiteSpace(person.PrimaryPhone) && !string.IsNullOrWhiteSpace(normalizedPhone))
                {
                    person.PrimaryPhone = normalizedPhone;
                    entryChanged = true;
                }
                if (string.IsNullOrWhiteSpace(person.Whatsapp) && !string.IsNullOrWhiteSpace(normalizedPhone))
                {
                    person.Whatsapp = normalizedPhone;
                    entryChanged = true;
                }
                if (string.IsNullOrWhiteSpace(person.PrimaryEmail) && !string.IsNullOrWhiteSpace(apartment.Email))
                {
                    person.PrimaryEmail = apartment.Email.Trim();
                    entryChanged = true;
                }

                var account = accounts.SingleOrDefault(item => item.PersonId == person.PersonId);
                if (account is null)
                {
                    account = CreateAccount(person.PersonId, now);
                    accounts.Add(account);
                    db.UserAccounts.Add(account);
                    entryChanged = true;
                }
                if (string.IsNullOrWhiteSpace(account.NormalizedEmail) && !string.IsNullOrWhiteSpace(person.PrimaryEmail))
                {
                    account.NormalizedEmail = person.PrimaryEmail.Trim().ToUpperInvariant();
                    entryChanged = true;
                }
                if (account.AccountStatus == 3)
                {
                    var hasOtherActiveRole = assignments.Any(item => item.AccountId == account.AccountId
                        && item.RoleKey != "resident" && item.RevokedAtUtc == null
                        && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now));
                    if (!hasOtherActiveRole)
                    {
                        account.AccountStatus = 0;
                        account.MustChangePin = true;
                        account.SecurityStamp = Guid.NewGuid().ToString("N");
                        foreach (var credential in credentials.Where(item =>
                            item.AccountId == account.AccountId && item.RevokedAtUtc == null))
                            credential.RevokedAtUtc = now;
                        accountsWithPreexistingCredentials.Remove(account.AccountId);
                        entryChanged = true;
                    }
                }

                // Preserve usable legacy apartment PINs by hashing them onto the shared account.
                // Once an account already has a credential, never replace or weaken that credential.
                var legacyPin = apartment.Pin?.Trim();
                if (!accountsWithPreexistingCredentials.Contains(account.AccountId) && IsValidIssuedPin(legacyPin))
                {
                    var accountCredentials = credentials.Where(item => item.AccountId == account.AccountId
                        && item.CredentialType == 0 && item.RevokedAtUtc == null
                        && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now)).ToList();
                    var pinAlreadyImported = accountCredentials.Any(item =>
                        (item.HashAlgorithm == "BCrypt.Net-Next" || item.HashAlgorithm == "bcrypt-v1")
                        && _hasher.VerifyPin(legacyPin!, item.CredentialHash));
                    if (!pinAlreadyImported)
                    {
                        var credential = new UserCredentialEntity
                        {
                            CredentialId = Guid.NewGuid(),
                            AccountId = account.AccountId,
                            CredentialType = 0,
                            CredentialHash = _hasher.HashPin(legacyPin!),
                            HashAlgorithm = "BCrypt.Net-Next",
                            CreatedAtUtc = now
                        };
                        credentials.Add(credential);
                        db.UserCredentials.Add(credential);
                        account.MustChangePin = true;
                        if (account.AccountStatus == 0 && accountCredentials.Count == 0)
                        {
                            account.AccountStatus = 1;
                            account.SecurityStamp = Guid.NewGuid().ToString("N");
                        }
                        entryChanged = true;
                    }
                }

                if (activeOccupancies.Count == 0)
                {
                    var hasPrimary = occupancies.Any(item => item.BuildingId == apartment.BuildingId
                        && item.ApartmentId == apartment.Id && item.IsPrimary
                        && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now));
                    var occupancy = new ApartmentOccupancyEntity
                    {
                        OccupancyId = Guid.NewGuid(),
                        BuildingId = apartment.BuildingId,
                        ApartmentId = apartment.Id,
                        PersonId = person.PersonId,
                        OccupancyType = 1,
                        IsPrimary = !hasPrimary,
                        ValidFromUtc = now,
                        RecordedAtUtc = now,
                        RecordedByAccountId = parsedActorId,
                        Notes = "Migrated from Apartments.Owner, Phone and Email; apartment data remains independent."
                    };
                    occupancies.Add(occupancy);
                    db.ApartmentOccupancies.Add(occupancy);
                    entryChanged = true;
                }
                else if (activeOccupancies[0].PersonId != person.PersonId)
                {
                    result.EntriesFailed++;
                    result.Errors.Add($"Apartment {apartment.BuildingId}/{apartment.Id}: existing occupancy belongs to a different person.");
                    continue;
                }

                var residentScopeExists = assignments.Any(item =>
                    item.AccountId == account.AccountId && item.RoleKey == "resident" && item.ScopeType == 2
                    && item.ScopeBuildingId == apartment.BuildingId && item.ScopeApartmentId == apartment.Id
                    && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                    && (item.ValidToUtc == null || item.ValidToUtc > now));
                if (!residentScopeExists)
                {
                    var assignment = new UserRoleAssignmentEntity
                    {
                        RoleAssignmentId = Guid.NewGuid(),
                        AccountId = account.AccountId,
                        RoleKey = "resident",
                        ScopeType = 2,
                        ScopeBuildingId = apartment.BuildingId,
                        ScopeApartmentId = apartment.Id,
                        ValidFromUtc = now,
                        GrantedAtUtc = now,
                        GrantedByAccountId = parsedActorId,
                        GrantReason = "Resident scope migrated from the apartment owner record."
                    };
                    assignments.Add(assignment);
                    db.UserRoleAssignments.Add(assignment);
                    entryChanged = true;
                }

                if (entryChanged)
                {
                    changed = true;
                    result.EntriesMigrated++;
                }
                else
                {
                    result.EntriesSkipped++;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                result.EntriesFailed++;
                result.Errors.Add($"Apartment {apartment.BuildingId}/{apartment.Id}: migration failed ({ex.GetType().Name}).");
                _logger.LogWarning(ex, "Apartment resident migration failed for {BuildingId}/{ApartmentId}.",
                    apartment.BuildingId, apartment.Id);
            }
        }

        if (!dryRun)
        {
            await db.SaveChangesAsync();
            await transaction!.CommitAsync();
            if (changed || mergedPersonRows > 0)
            {
                await _audit.LogAsync(
                    action: "resident.apartment_occupancy_migration",
                    buildingId: buildingId,
                    userId: actorId ?? "system",
                    userRole: "superadmin",
                    metadata: new
                    {
                        buildingId,
                        entriesFound = result.EntriesFound,
                        entriesMigrated = result.EntriesMigrated,
                        entriesSkipped = result.EntriesSkipped,
                        entriesFailed = result.EntriesFailed,
                        mergedPersonRows,
                        dryRun = false
                    },
                    severity: result.EntriesFailed > 0 ? "warning" : "info");
            }
        }

        timer.Stop();
        result.Duration = timer.Elapsed;
        result.Details.Add($"Apartments scanned: {sourceRows.Count}");
        result.Details.Add($"Duplicate phone identity rows consolidated: {mergedPersonRows}");
        result.Details.Add($"Occupancy links planned or created: {result.EntriesMigrated}");
        result.Details.Add($"Already complete: {result.EntriesSkipped}");
        result.Details.Add($"Needs review: {result.EntriesFailed}");
        return result;
    }
}
