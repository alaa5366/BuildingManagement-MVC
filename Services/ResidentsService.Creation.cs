using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Resident account creation and signed Excel import provisioning.</summary>
public sealed partial class ResidentsService
{

    /// <summary>
    /// Creates independent resident identities for a signed Excel import. A shared phone number is
    /// intentionally allowed when each account has a distinct PIN; the PIN is stored only as a hash.
    /// The first matching account may also receive the building-admin role while retaining its
    /// apartment-scoped resident grants.
    /// </summary>
    public async Task<int> CreateImportedAccountsAsync(
        string buildingId,
        IReadOnlyCollection<ImportedResidentAccount> importedAccounts,
        string createdBy,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || importedAccounts.Count == 0)
            throw new ArgumentException("A building and at least one imported account are required.");

        if (importedAccounts.Count(item => item.IsBuildingAdmin) != 1)
            throw new InvalidOperationException("Exactly one building administrator must be provisioned.");

        var normalizedAccounts = importedAccounts.Select(item =>
        {
            var phone = AuthHelpers.NormalizePhone(item.Phone);
            if (string.IsNullOrWhiteSpace(item.Name) || item.Name.Trim().Length < 2 ||
                string.IsNullOrWhiteSpace(phone) ||
                string.IsNullOrEmpty(item.Pin) || item.Pin.Length is < 6 or > 12 ||
                item.Pin.Any(character => character < '0' || character > '9'))
                throw new ArgumentException("Each imported account requires a name, valid phone, and 6-12 digit PIN.");

            return new ImportedResidentAccount(
                item.Name.Trim(),
                phone,
                item.Pin,
                item.ApartmentIds.Distinct(StringComparer.Ordinal).ToArray(),
                item.IsBuildingAdmin);
        }).ToList();

        if (normalizedAccounts.GroupBy(item => new { item.Phone, item.Pin })
            .Any(group => group.Count() > 1))
            throw new InvalidOperationException("Duplicate phone/PIN combinations cannot identify independent accounts.");

        var allApartmentIds = normalizedAccounts.SelectMany(item => item.ApartmentIds)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (allApartmentIds.Length != normalizedAccounts.Sum(item => item.ApartmentIds.Count))
            throw new InvalidOperationException("An apartment can belong to only one imported resident account.");

        var actorId = Guid.TryParse(createdBy, out var parsedActor) ? parsedActor : (Guid?)null;
        var now = DateTime.UtcNow;

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable, cancellationToken);

        if (!await db.Buildings.AnyAsync(item => item.Id == buildingId, cancellationToken))
            throw new InvalidOperationException("building-not-found");

        var apartments = await db.Apartments.AsNoTracking()
            .Where(item => item.BuildingId == buildingId && allApartmentIds.Contains(item.Id))
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        if (apartments.Count != allApartmentIds.Length)
            throw new InvalidOperationException("An imported apartment does not belong to the new building.");

        if (allApartmentIds.Length > 0 && await db.ApartmentOccupancies.AnyAsync(item =>
            item.BuildingId == buildingId && allApartmentIds.Contains(item.ApartmentId)
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now), cancellationToken))
            throw new InvalidOperationException("An imported apartment already has an active resident.");

        var requiredRoles = new List<string>();
        if (normalizedAccounts.Any(item => item.ApartmentIds.Count > 0))
            requiredRoles.Add("resident");
        if (normalizedAccounts.Any(item => item.IsBuildingAdmin))
            requiredRoles.Add("building-admin");

        var activeRoles = await db.RoleDefinitions.AsNoTracking()
            .Where(item => requiredRoles.Contains(item.RoleKey) && item.IsActive)
            .Select(item => item.RoleKey)
            .ToListAsync(cancellationToken);
        if (requiredRoles.Any(role => !activeRoles.Contains(role, StringComparer.Ordinal)))
            throw new InvalidOperationException("A required resident or building-admin role is not active.");

        foreach (var imported in normalizedAccounts)
        {
            var personId = Guid.NewGuid();
            var accountId = Guid.NewGuid();
            var person = new PersonEntity
            {
                PersonId = personId,
                DisplayName = imported.Name,
                PrimaryPhone = imported.Phone,
                Whatsapp = imported.Phone,
                CreatedAtUtc = now
            };
            var account = new UserAccountEntity
            {
                AccountId = accountId,
                PersonId = personId,
                AccountStatus = 1,
                // The Excel PIN is a bootstrap secret: each resident must choose
                // a personal PIN on first sign-in before using the account.
                MustChangePin = true,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now
            };

            db.Persons.Add(person);
            db.UserAccounts.Add(account);
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(),
                AccountId = accountId,
                CredentialType = 0,
                CredentialHash = _hasher.HashPin(imported.Pin),
                HashAlgorithm = "BCrypt.Net-Next",
                CreatedAtUtc = now
            });

            foreach (var apartmentId in imported.ApartmentIds)
            {
                db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(),
                    BuildingId = buildingId,
                    ApartmentId = apartmentId,
                    PersonId = personId,
                    OccupancyType = 1,
                    IsPrimary = true,
                    ValidFromUtc = now,
                    RecordedAtUtc = now,
                    RecordedByAccountId = actorId,
                    Notes = "Resident account provisioned from signed Excel building import."
                });
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = accountId,
                    RoleKey = "resident",
                    ScopeType = 2,
                    ScopeBuildingId = buildingId,
                    ScopeApartmentId = apartmentId,
                    ValidFromUtc = now,
                    GrantedAtUtc = now,
                    GrantedByAccountId = actorId,
                    GrantReason = "Resident account provisioned from Excel building import"
                });
                AddAudit(db, actorId, createdBy, buildingId, apartmentId,
                    "resident.excel_import.create",
                    new { accountId, personId, credentialIssued = true, pinLength = imported.Pin.Length }, now);
            }

            if (imported.IsBuildingAdmin)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = accountId,
                    RoleKey = "building-admin",
                    ScopeType = 1,
                    ScopeBuildingId = buildingId,
                    ScopeApartmentId = null,
                    ValidFromUtc = now,
                    GrantedAtUtc = now,
                    GrantedByAccountId = actorId,
                    GrantReason = "Building administrator provisioned from Excel building import"
                });
                AddAudit(db, actorId, createdBy, buildingId,
                    imported.ApartmentIds.FirstOrDefault() ?? "building-admin",
                    "building.admin.excel_import.grant",
                    new { accountId, personId, roleKey = "building-admin" }, now);
            }

            await TenantMembershipProvisioner.EnsureForBuildingAsync(
                db, buildingId, accountId,
                imported.IsBuildingAdmin ? TenantMembershipRole.Administrator : TenantMembershipRole.Viewer,
                now, cancellationToken);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return normalizedAccounts.Count;
    }

    /// <summary>Registers a person and an effective-dated apartment occupancy.</summary>
    /// <remarks>A normalized phone identifies a shared login when exactly one active person matches it. Apartment occupancy remains a separate, apartment-scoped record. A newly created login is pending and has no credential.</remarks>
    public async Task<Guid> CreateAsync(
        string buildingId, string apartmentId,
        string name, string phone, string whatsapp, string? email,
        bool isPrimary, bool isOwner, string createdBy,
        Guid? existingPersonId = null, bool createLoginAccount = true, Guid? registrationPersonId = null, bool allowCrossBuildingReuse = false, string? initialPin = null)
    {
        if (!existingPersonId.HasValue && (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 2))
            throw new ArgumentException("A valid resident name is required for a new person.");

        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(createdBy, out var parsedActor) ? parsedActor : (Guid?)null;
        var normalizedPhone = AuthHelpers.NormalizePhone(phone);
        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);

        if (!await db.Apartments.AnyAsync(item => item.BuildingId == buildingId && item.Id == apartmentId))
            throw new InvalidOperationException("apartment-not-found");

        PersonEntity? person = null;
        var personCreated = false;
        if (existingPersonId.HasValue)
        {
            person = await db.Persons.SingleOrDefaultAsync(item => item.PersonId == existingPersonId.Value && !item.IsArchived)
                ?? throw new InvalidOperationException("resident-person-not-found");
            if (!allowCrossBuildingReuse && !await db.ApartmentOccupancies.AnyAsync(item => item.PersonId == person.PersonId
                && item.BuildingId == buildingId))
                throw new InvalidOperationException("resident-person-outside-building-scope");
        }
        else
        {
            if (registrationPersonId.HasValue)
            {
                person = await db.Persons.SingleOrDefaultAsync(item => item.PersonId == registrationPersonId.Value);
                if (person?.IsArchived == true) throw new InvalidOperationException("resident-person-archived");
                if (person is not null && !allowCrossBuildingReuse && !await db.ApartmentOccupancies.AnyAsync(item => item.PersonId == person.PersonId
                    && item.BuildingId == buildingId))
                    throw new InvalidOperationException("resident-person-outside-building-scope");
            }
            if (person is null && !string.IsNullOrWhiteSpace(normalizedPhone))
            {
                var phoneCandidates = await db.Persons
                    .Where(item => !item.IsArchived && item.PrimaryPhone != null
                        && !db.UserAccounts.Any(account => account.PersonId == item.PersonId
                            && db.UserRoleAssignments.Any(assignment => assignment.AccountId == account.AccountId
                                && assignment.RoleKey == "superadmin" && assignment.RevokedAtUtc == null)))
                    .ToListAsync();
                var matches = phoneCandidates.Where(item => string.Equals(
                    AuthHelpers.NormalizePhone(item.PrimaryPhone), normalizedPhone, StringComparison.Ordinal))
                    .ToList();
                if (matches.Count == 1)
                {
                    person = matches[0];
                }
                else if (matches.Count > 1)
                {
                    var personIds = matches.Select(item => item.PersonId).ToHashSet();
                    var candidateAccounts = await db.UserAccounts.AsNoTracking()
                        .Where(item => personIds.Contains(item.PersonId)).ToListAsync();
                    var accountIds = candidateAccounts.Select(item => item.AccountId).ToHashSet();
                    var candidateAssignments = await db.UserRoleAssignments.AsNoTracking()
                        .Where(item => accountIds.Contains(item.AccountId)).ToListAsync();
                    var candidateCredentials = await db.UserCredentials.AsNoTracking()
                        .Where(item => accountIds.Contains(item.AccountId)).ToListAsync();
                    var candidateFactors = await db.Set<UserTwoFactorSettingEntity>().AsNoTracking()
                        .Where(item => accountIds.Contains(item.AccountId)).ToListAsync();
                    person = SelectCanonicalPerson(matches, candidateAccounts, candidateAssignments,
                        candidateCredentials, candidateFactors, DateTime.UtcNow);
                }
                if (person is not null && !allowCrossBuildingReuse
                    && !await db.ApartmentOccupancies.AnyAsync(item =>
                        item.PersonId == person.PersonId && item.BuildingId == buildingId))
                    throw new InvalidOperationException("resident-person-outside-building-scope");
            }

            if (person is null)
            {
                if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 2)
                    throw new ArgumentException("A valid resident name is required for a new person.");
                person = new PersonEntity
                {
                    PersonId = registrationPersonId ?? Guid.NewGuid(), DisplayName = name.Trim(),
                    PrimaryPhone = string.IsNullOrWhiteSpace(normalizedPhone) ? null : normalizedPhone,
                    Whatsapp = AuthHelpers.NormalizePhone(string.IsNullOrWhiteSpace(whatsapp) ? normalizedPhone : whatsapp),
                    PrimaryEmail = string.IsNullOrWhiteSpace(email) ? null : email.Trim(), CreatedAtUtc = now
                };
                db.Persons.Add(person);
                personCreated = true;
            }
        }

        var existingOccupancy = await db.ApartmentOccupancies.SingleOrDefaultAsync(item =>
            item.PersonId == person.PersonId && item.BuildingId == buildingId && item.ApartmentId == apartmentId
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now));
        if (!personCreated && (existingPersonId.HasValue || registrationPersonId.HasValue))
        {
            var profileChanged = false;
            if (string.IsNullOrWhiteSpace(person.PrimaryPhone) && !string.IsNullOrWhiteSpace(normalizedPhone))
            {
                person.PrimaryPhone = normalizedPhone;
                profileChanged = true;
            }
            if (string.IsNullOrWhiteSpace(person.Whatsapp))
            {
                person.Whatsapp = AuthHelpers.NormalizePhone(string.IsNullOrWhiteSpace(whatsapp) ? normalizedPhone : whatsapp);
                profileChanged = true;
            }
            if (string.IsNullOrWhiteSpace(person.PrimaryEmail) && !string.IsNullOrWhiteSpace(email))
            {
                person.PrimaryEmail = email.Trim();
                profileChanged = true;
            }
            if (profileChanged) person.UpdatedAtUtc = now;
        }

        UserAccountEntity? account = null;
        var accountCreated = false;
        if (createLoginAccount)
        {
            account = await db.UserAccounts.SingleOrDefaultAsync(item => item.PersonId == person.PersonId);
            if (account is null)
            {
                account = CreateAccount(person.PersonId, now);
                db.UserAccounts.Add(account);
                accountCreated = true;
            }
            else if (account.AccountStatus == 3)
            {
                // A returning resident must re-enroll; do not silently reactivate an old credential.
                account.AccountStatus = 0;
                account.MustChangePin = true;
                account.SecurityStamp = Guid.NewGuid().ToString("N");
                var credentials = await db.UserCredentials.Where(item => item.AccountId == account.AccountId
                    && item.RevokedAtUtc == null).ToListAsync();
                foreach (var credential in credentials) credential.RevokedAtUtc = now;
            }
        }

        var residentRole = await db.RoleDefinitions.SingleOrDefaultAsync(role => role.RoleKey == "resident");
        if (residentRole is null)
        {
            residentRole = new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true };
            db.RoleDefinitions.Add(residentRole);
        }
        else if (!residentRole.IsActive)
        {
            throw new InvalidOperationException("resident-role-inactive");
        }

        if (existingOccupancy is null && isPrimary)
        {
            var existingPrimary = await db.ApartmentOccupancies.Where(item =>
                item.BuildingId == buildingId && item.ApartmentId == apartmentId
                && item.IsPrimary && item.ValidToUtc == null).ToListAsync();
            foreach (var item in existingPrimary) item.IsPrimary = false;
        }

        var occupancy = existingOccupancy ?? new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = buildingId, ApartmentId = apartmentId,
            PersonId = person.PersonId, OccupancyType = isOwner ? (byte)1 : (byte)2,
            IsPrimary = isPrimary, ValidFromUtc = now, RecordedAtUtc = now, RecordedByAccountId = actorId
        };
        if (existingOccupancy is null) db.ApartmentOccupancies.Add(occupancy);

        if (account is not null)
        {
            var hasScope = await db.UserRoleAssignments.AnyAsync(item => item.AccountId == account.AccountId
                && item.RoleKey == "resident" && item.ScopeType == 2
                && item.ScopeBuildingId == buildingId && item.ScopeApartmentId == apartmentId
                && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                && (item.ValidToUtc == null || item.ValidToUtc > now));
            if (!hasScope)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "resident",
                    ScopeType = 2, ScopeBuildingId = buildingId, ScopeApartmentId = apartmentId,
                    ValidFromUtc = now, GrantedAtUtc = now, GrantedByAccountId = actorId,
                    GrantReason = "Resident occupancy created"
                });
            }
        }

        if (account is not null && !string.IsNullOrWhiteSpace(initialPin))
        {
            if (!IsValidIssuedPin(initialPin))
                throw new ArgumentException("A valid 6-12 digit PIN is required.", nameof(initialPin));

            // Never replace a working credential: an existing resident keeps the PIN.
            var hasActiveCredential = await db.UserCredentials.AnyAsync(item => item.AccountId == account.AccountId
                && item.CredentialType == 0 && item.RevokedAtUtc == null
                && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now));
            if (!hasActiveCredential)
            {
                db.UserCredentials.Add(new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(),
                    AccountId = account.AccountId,
                    CredentialType = 0,
                    CredentialHash = _hasher.HashPin(initialPin),
                    HashAlgorithm = "BCrypt.Net-Next",
                    CreatedAtUtc = now
                });
                account.AccountStatus = 1;
                account.MustChangePin = true;
                account.SecurityStamp = Guid.NewGuid().ToString("N");
                AddAudit(db, actorId, createdBy, buildingId, apartmentId, "resident.account.initial-pin.issue",
                    new { accountId = account.AccountId, mustChangePin = true }, now);
            }
        }

        // Sign-in resolves the building scope against the tenant, so a resident added
        // after tenant provisioning still needs a membership to enter immediately.
        if (account is not null)
            await TenantMembershipProvisioner.EnsureForBuildingAsync(
                db, buildingId, account.AccountId, TenantMembershipRole.Viewer, now);

        if (personCreated)
            AddAudit(db, actorId, createdBy, buildingId, apartmentId, "resident.person.create",
                new { personId = person.PersonId }, now);
        if (accountCreated)
            AddAudit(db, actorId, createdBy, buildingId, apartmentId, "resident.account.pending.create",
                new { accountId = account!.AccountId, personId = person.PersonId, accountStatus = account.AccountStatus, credentialIssued = false }, now);
        if (existingOccupancy is null)
            AddAudit(db, actorId, createdBy, buildingId, apartmentId, "resident.occupancy.create",
                new { occupancyId = occupancy.OccupancyId, personId = person.PersonId, accountId = account?.AccountId }, now);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return occupancy.OccupancyId;
    }



    private UserAccountEntity CreateAccount(Guid personId, DateTime now) => new()
    {
        AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = 0,
        MustChangePin = true, SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = now
    };
}
