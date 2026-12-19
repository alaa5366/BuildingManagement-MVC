using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Administrator creation.</summary>
public sealed partial class AdminManagementService
{

    /// <summary> Creates or saves data through CreateAdminAsync. </summary>
    public async Task<string> CreateAdminAsync(
        string name, string phone, string buildingId, string pin,
        List<string> permissions, string createdBy, bool linkExistingResident = false)
    {
        var displayName = (name ?? "").Trim();
        var normalizedPhone = AuthHelpers.NormalizePhone(phone);
        if (displayName.Length is < 2 or > 160 || string.IsNullOrWhiteSpace(normalizedPhone))
            throw new ArgumentException("A valid administrator name and phone number are required.");
        if (!linkExistingResident && !IsValidPin(pin))
            throw new ArgumentException("PIN must contain 6 to 12 digits.");
        if (string.IsNullOrWhiteSpace(buildingId) || buildingId.Length > 64)
            throw new ArgumentException("A valid building is required.");

        var now = DateTime.UtcNow;
        var grantedBy = Guid.TryParse(createdBy, out var actorId) ? actorId : (Guid?)null;
        var selectedPermissions = NormalizePermissions(permissions);

        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var buildingExists = await db.Buildings.AnyAsync(item => item.Id == buildingId);
        if (!buildingExists) throw new InvalidOperationException("The selected building does not exist.");

        PersonEntity? person = null;
        Guid? linkedResidentAccountId = null;
        if (linkExistingResident)
        {
            var matchingPeople = await db.Persons
                .Where(item => !item.IsArchived && item.PrimaryPhone != null)
                .ToListAsync();
            matchingPeople = matchingPeople.Where(item => string.Equals(
                AuthHelpers.NormalizePhone(item.PrimaryPhone), normalizedPhone, StringComparison.Ordinal)).ToList();
            var matchingPersonIds = matchingPeople.Select(item => item.PersonId).ToHashSet();
            var matchingAccounts = await db.UserAccounts.AsNoTracking()
                .Where(item => matchingPersonIds.Contains(item.PersonId)).ToListAsync();
            var matchingAccountIds = matchingAccounts.Select(item => item.AccountId).ToHashSet();
            var activeAssignments = await db.UserRoleAssignments.AsNoTracking()
                .Where(item => matchingAccountIds.Contains(item.AccountId)
                    && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                    && (item.ValidToUtc == null || item.ValidToUtc > now))
                .ToListAsync();
            var eligibleAccountIds = activeAssignments
                .Where(item => item.RoleKey == "resident" && item.ScopeType == 2)
                .Select(item => item.AccountId).ToHashSet();
            var alreadyAdminAccountIds = activeAssignments
                .Where(item => item.RoleKey == "admin" || item.RoleKey == "building-admin" || item.RoleKey == "superadmin")
                .Select(item => item.AccountId).ToHashSet();
            var eligibleAccounts = matchingAccounts
                .Where(item => eligibleAccountIds.Contains(item.AccountId)
                    && !alreadyAdminAccountIds.Contains(item.AccountId))
                .ToList();
            if (eligibleAccounts.Count == 0)
                throw new InvalidOperationException("admin-link-existing-resident-not-found");
            if (eligibleAccounts.Count != 1)
                throw new InvalidOperationException("admin-link-existing-resident-ambiguous");
            linkedResidentAccountId = eligibleAccounts[0].AccountId;
            person = matchingPeople.Single(item => item.PersonId == eligibleAccounts[0].PersonId);
        }

        var personCreated = person is null;
        if (person is null)
        {
            person = new PersonEntity
            {
                PersonId = Guid.NewGuid(),
                DisplayName = displayName,
                PrimaryPhone = normalizedPhone,
                Whatsapp = normalizedPhone,
                CreatedAtUtc = now
            };
            db.Persons.Add(person);
        }

        var account = linkedResidentAccountId.HasValue
            ? await db.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == linkedResidentAccountId.Value)
            : await db.UserAccounts.SingleOrDefaultAsync(item => item.PersonId == person.PersonId);
        var accountCreated = account is null;
        if (account is null)
        {
            var newAccountId = Guid.NewGuid();
            account = new UserAccountEntity
            {
                AccountId = newAccountId,
                PersonId = person.PersonId,
                AccountStatus = 1,
                MustChangePin = false,
                NormalizedEmail = AuthHelpers.AdminEmailForPhone(buildingId, normalizedPhone)
                    .Replace("@building.local", $"-{newAccountId:N}@building.local", StringComparison.Ordinal)
                    .ToUpperInvariant(),
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now
            };
            db.UserAccounts.Add(account);
        }
        else if (account.AccountStatus is 2 or 3)
        {
            throw new InvalidOperationException("admin-existing-account-disabled");
        }
        else if (linkExistingResident && account.AccountStatus != 1)
        {
            throw new InvalidOperationException("admin-linked-resident-account-must-be-active");
        }

        var activeCredentialExists = await db.UserCredentials.AnyAsync(item =>
            item.AccountId == account.AccountId && item.CredentialType == 0
            && item.RevokedAtUtc == null && (item.ExpiresAtUtc == null || item.ExpiresAtUtc > now));
        var credentialCreated = false;
        if (linkExistingResident && !activeCredentialExists)
            throw new InvalidOperationException("admin-linked-resident-account-has-no-active-pin");
        if (!activeCredentialExists)
        {
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(),
                AccountId = account.AccountId,
                CredentialType = 0,
                CredentialHash = _hasher.HashPin(pin),
                HashAlgorithm = "BCrypt.Net-Next",
                CreatedAtUtc = now
            });
            account.MustChangePin = false;
            credentialCreated = true;
        }
        account.AccountStatus = 1;
        account.NormalizedEmail ??= AuthHelpers.AdminEmailForPhone(buildingId, normalizedPhone).Replace("@building.local", $"-{account.AccountId:N}@building.local", StringComparison.Ordinal).ToUpperInvariant();
        account.SecurityStamp = Guid.NewGuid().ToString("N");

        var adminRole = await db.RoleDefinitions.SingleOrDefaultAsync(item => item.RoleKey == "building-admin");
        if (adminRole is null)
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "building-admin", DisplayName = "Building Administrator",
                IsSystemRole = true, IsActive = true
            });
        else if (!adminRole.IsActive)
            throw new InvalidOperationException("building-admin-role-inactive");

        // If this person already occupies apartments but did not yet have a login,
        // provision the Resident scopes on the same account instead of creating an
        // Admin-only identity for someone who is also a resident.
        var activeOccupancies = await db.ApartmentOccupancies.Where(item =>
            item.PersonId == person.PersonId && item.ValidFromUtc <= now
            && (item.ValidToUtc == null || item.ValidToUtc > now)).ToListAsync();
        if (activeOccupancies.Count > 0)
        {
            var residentRole = await db.RoleDefinitions.SingleOrDefaultAsync(item => item.RoleKey == "resident");
            if (residentRole is null)
                db.RoleDefinitions.Add(new RoleDefinitionEntity
                {
                    RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true
                });
            else if (!residentRole.IsActive)
                throw new InvalidOperationException("resident-role-inactive");

            foreach (var occupancy in activeOccupancies)
            {
                var residentScopeExists = await db.UserRoleAssignments.AnyAsync(item =>
                    item.AccountId == account.AccountId && item.RoleKey == "resident" && item.ScopeType == 2
                    && item.ScopeBuildingId == occupancy.BuildingId && item.ScopeApartmentId == occupancy.ApartmentId
                    && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                    && (item.ValidToUtc == null || item.ValidToUtc > now));
                if (!residentScopeExists)
                {
                    db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                    {
                        RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId,
                        RoleKey = "resident", ScopeType = 2,
                        ScopeBuildingId = occupancy.BuildingId, ScopeApartmentId = occupancy.ApartmentId,
                        ValidFromUtc = now, GrantedAtUtc = now, GrantedByAccountId = grantedBy,
                        GrantReason = "Resident access linked to the shared account during Admin activation"
                    });
                }
            }
        }

        var assignmentExists = await db.UserRoleAssignments.AnyAsync(item =>
            item.AccountId == account.AccountId && item.RoleKey == "building-admin"
            && item.ScopeType == 1 && item.ScopeBuildingId == buildingId
            && item.RevokedAtUtc == null && item.ValidFromUtc <= now
            && (item.ValidToUtc == null || item.ValidToUtc > now));
        if (!assignmentExists)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(),
                AccountId = account.AccountId,
                RoleKey = "building-admin",
                ScopeType = 1,
                ScopeBuildingId = buildingId,
                ValidFromUtc = now,
                GrantedAtUtc = now,
                GrantedByAccountId = grantedBy,
                GrantReason = "Administrator access granted"
            });
        }
        AddPermissionOverrides(db, account.AccountId, new[] { buildingId }, selectedPermissions, grantedBy, now);
        // Administrators added after tenant provisioning still need a tenant membership
        // so the building scope resolves when they sign in.
        await TenantMembershipProvisioner.EnsureForBuildingAsync(
            db, buildingId, account.AccountId, TenantMembershipRole.Administrator, now);
        db.AuditEvents.Add(CreateAudit(grantedBy, createdBy, buildingId, "admin.create",
            account.AccountId.ToString("D"), new
            {
                accountId = account.AccountId, personId = person.PersonId, personCreated, accountCreated,
                credentialCreated, reusedExistingIdentity = !personCreated,
                phone = normalizedPhone, permissions = selectedPermissions
            }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return account.AccountId.ToString("D");
    }

    private static AuditEventEntity CreateAudit(Guid? actorAccountId, string? actorReference,
        string? buildingId, string eventType, string resourceReference, object details, DateTime now) => new()
    {
        AuditEventId = Guid.NewGuid(),
        OccurredAtUtc = now,
        ActorAccountId = actorAccountId,
        ActorReference = string.IsNullOrWhiteSpace(actorReference) ? "system" : actorReference,
        BuildingId = buildingId,
        EventCategory = "Administration",
        EventType = eventType,
        ResourceType = "UserAccount",
        ResourceReference = resourceReference,
        Outcome = 0,
        SafeDetailsJson = System.Text.Json.JsonSerializer.Serialize(details)
    };
}
