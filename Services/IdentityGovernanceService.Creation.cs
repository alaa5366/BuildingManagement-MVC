using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Person, account and occupancy creation.</summary>
public sealed partial class IdentityGovernanceService
{

    /// <summary>Creates a person and records the governance action in the audit trail.</summary>
    public async Task<(bool Success, string Message)> CreatePersonAsync(string displayName, string? legalName, string? phone, string? email, Guid actor, CancellationToken ct)
    {
        displayName = (displayName ?? "").Trim();
        legalName = Clean(legalName, 200); phone = Clean(phone, 32); email = Clean(email, 254);
        if (displayName.Length is < 2 or > 160) return (false, "اسم العرض مطلوب وبحد أقصى 160 حرفًا.");
        await using var db = await _factory.CreateDbContextAsync(ct);
        var now = DateTime.UtcNow;
        var person = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = displayName, LegalName = legalName, PrimaryPhone = phone, PrimaryEmail = email, CreatedAtUtc = now };
        db.Persons.Add(person);
        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("identity.person.created", userId: actor.ToString(), userRole: "superadmin", metadata: new { person.PersonId, person.DisplayName, phoneProvided = phone != null, emailProvided = email != null });
        return (true, "تم إنشاء الهوية. لم يتم إنشاء حساب دخول تلقائيًا.");
    }

    /// <summary>Creates an occupancy transaction and ensures a pending account exists when needed.</summary>
    public async Task<(bool Success, string Message)> CreateOccupancyAsync(Guid personId, string buildingId, string apartmentId, byte occupancyType, bool isPrimary, DateTime validFromUtc, string? notes, Guid actor, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var person = await db.Persons.SingleOrDefaultAsync(x => x.PersonId == personId && !x.IsArchived, ct);
        if (person == null) return (false, "The person does not exist or is archived.");
        if (occupancyType > 3 || string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
            return (false, "The occupancy details are invalid.");
        if (!await db.Apartments.AnyAsync(x => x.BuildingId == buildingId && x.Id == apartmentId, ct))
            return (false, "The selected apartment does not exist in the selected building.");
        if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == "resident" && x.IsActive, ct))
            return (false, "The resident role is unavailable; no occupancy or account changes were made.");
        if (await db.ApartmentOccupancies.AnyAsync(x => x.PersonId == personId && x.BuildingId == buildingId && x.ApartmentId == apartmentId && (x.ValidToUtc == null || x.ValidToUtc > validFromUtc), ct))
            return (false, "An overlapping occupancy already exists for this person and apartment.");
        if (isPrimary && await db.ApartmentOccupancies.AnyAsync(x => x.BuildingId == buildingId && x.ApartmentId == apartmentId && x.IsPrimary && (x.ValidToUtc == null || x.ValidToUtc > validFromUtc), ct))
            return (false, "Another primary occupancy overlaps this apartment period.");

        var now = DateTime.UtcNow;
        var entity = new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), PersonId = personId, BuildingId = buildingId, ApartmentId = apartmentId,
            OccupancyType = occupancyType, IsPrimary = isPrimary,
            ValidFromUtc = DateTime.SpecifyKind(validFromUtc, DateTimeKind.Utc), RecordedAtUtc = now,
            RecordedByAccountId = actor, Notes = Clean(notes, 1000)
        };
        db.ApartmentOccupancies.Add(entity);

        var account = await db.UserAccounts.SingleOrDefaultAsync(x => x.PersonId == personId, ct);
        var createdPendingAccount = account == null;
        if (account == null)
        {
            account = new UserAccountEntity
            {
                AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = PendingAccountStatus,
                MustChangePin = true,
                NormalizedEmail = string.IsNullOrWhiteSpace(person.PrimaryEmail) ? null : person.PrimaryEmail.Trim().ToUpperInvariant(),
                SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = now
            };
            db.UserAccounts.Add(account);
        }

        var hasOverlappingResidentRole = await db.UserRoleAssignments.AnyAsync(x =>
            x.AccountId == account.AccountId && x.RoleKey == "resident" && x.ScopeType == 2 &&
            x.ScopeBuildingId == buildingId && x.ScopeApartmentId == apartmentId && x.RevokedAtUtc == null &&
            (x.ValidToUtc == null || x.ValidToUtc > entity.ValidFromUtc) &&
            x.ValidFromUtc < (entity.ValidToUtc ?? DateTime.MaxValue), ct);
        if (!hasOverlappingResidentRole)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = buildingId, ScopeApartmentId = apartmentId,
                ValidFromUtc = entity.ValidFromUtc, GrantedAtUtc = now, GrantedByAccountId = actor,
                GrantReason = "Resident access provisioned with the apartment occupancy."
            });
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _audit.LogAsync("identity.occupancy.created", buildingId: buildingId, apartmentId: apartmentId,
            userId: actor.ToString(), userRole: "superadmin",
            metadata: new { entity.OccupancyId, personId, accountId = account.AccountId, pendingAccountCreated = createdPendingAccount, residentRoleProvisioned = !hasOverlappingResidentRole, credentialIssued = false });
        return (true, createdPendingAccount
            ? "Occupancy and pending resident account created. Issue an individual PIN only after identity and phone verification."
            : "Occupancy and apartment-scoped resident access created. Existing account credentials and other roles were preserved.");
    }

    /// <summary>Creates a pending account for a person who has an active occupancy.</summary>
    public async Task<(bool Success, string Message)> CreatePendingAccountAsync(Guid personId, Guid actor, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, ct);
        var person = await db.Persons.SingleOrDefaultAsync(x => x.PersonId == personId && !x.IsArchived, ct);
        if (person == null) return (false, "The person does not exist or is archived.");
        if (await db.UserAccounts.AnyAsync(x => x.PersonId == personId, ct))
            return (false, "An account already exists for this person; existing accounts are not modified.");
        var now = DateTime.UtcNow;
        var occupancies = await db.ApartmentOccupancies
            .Where(x => x.PersonId == personId && x.ValidFromUtc <= now && (x.ValidToUtc == null || x.ValidToUtc > now))
            .Select(x => new { x.BuildingId, x.ApartmentId })
            .Distinct()
            .ToListAsync(ct);
        if (occupancies.Count == 0)
            return (false, "An active apartment occupancy is required before creating a resident account.");
        if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == "resident" && x.IsActive, ct))
            return (false, "The resident role is unavailable; no account was created.");

        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = PendingAccountStatus,
            MustChangePin = true,
            NormalizedEmail = string.IsNullOrWhiteSpace(person.PrimaryEmail) ? null : person.PrimaryEmail.Trim().ToUpperInvariant(),
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = now
        };
        db.UserAccounts.Add(account);
        foreach (var occupancy in occupancies)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = occupancy.BuildingId, ScopeApartmentId = occupancy.ApartmentId,
                ValidFromUtc = now, GrantedAtUtc = now, GrantedByAccountId = actor,
                GrantReason = "Resident access provisioned with the pending account."
            });
        }
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        await _audit.LogAsync("identity.account.created.pending", userId: actor.ToString(), userRole: "superadmin",
            metadata: new { account.AccountId, personId, residentAssignments = occupancies.Count, credentialIssued = false, accountStatus = account.AccountStatus });
        return (true, "Pending resident account and apartment-scoped resident roles created. PIN issuance still requires identity and phone verification.");
    }
}
