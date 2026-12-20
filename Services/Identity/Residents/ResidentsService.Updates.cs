using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Resident profile, apartment and access updates.</summary>
public sealed partial class ResidentsService
{

    /// <summary> Updates account or operational data through UpdateAsync. </summary>
    public async Task UpdateAsync(
        string id, string name, string phone, string whatsapp, string? email,
        bool isPrimary, bool isOwner, string updatedBy)
    {
        if (!Guid.TryParse(id, out var occupancyId)) return;
        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(updatedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var occupancy = await db.ApartmentOccupancies.SingleOrDefaultAsync(item => item.OccupancyId == occupancyId);
        if (occupancy is null) return;
        var person = await db.Persons.SingleOrDefaultAsync(item => item.PersonId == occupancy.PersonId && !item.IsArchived);
        if (person is null) return;

        var normalizedPhone = AuthHelpers.NormalizePhone(phone);
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 2)
            throw new ArgumentException("A valid resident name is required.");

        if (isPrimary)
        {
            var existingPrimary = await db.ApartmentOccupancies.Where(item =>
                item.BuildingId == occupancy.BuildingId && item.ApartmentId == occupancy.ApartmentId
                && item.OccupancyId != occupancyId && item.IsPrimary && item.ValidToUtc == null).ToListAsync();
            foreach (var item in existingPrimary) item.IsPrimary = false;
        }
        person.DisplayName = name.Trim();
        person.PrimaryPhone = string.IsNullOrWhiteSpace(normalizedPhone) ? null : normalizedPhone;
        person.Whatsapp = AuthHelpers.NormalizePhone(string.IsNullOrWhiteSpace(whatsapp) ? normalizedPhone : whatsapp);
        person.PrimaryEmail = email?.Trim();
        person.UpdatedAtUtc = now;
        occupancy.IsPrimary = isPrimary;
        occupancy.OccupancyType = isOwner ? (byte)1 : (byte)2;
        AddAudit(db, actorId, updatedBy, occupancy.BuildingId, occupancy.ApartmentId, "resident.update",
            new { occupancyId, personId = person.PersonId }, now);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    /// <summary> Updates account or operational data through SetDisabledAsync. </summary>
    public async Task SetDisabledAsync(string id, bool disabled, string? reason, string updatedBy)
    {
        if (!Guid.TryParse(id, out var occupancyId)) return;
        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(updatedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        var occupancy = await db.ApartmentOccupancies.SingleOrDefaultAsync(item => item.OccupancyId == occupancyId);
        if (occupancy is null) return;
        var accountId = await db.UserAccounts.Where(item => item.PersonId == occupancy.PersonId)
            .Select(item => item.AccountId).SingleOrDefaultAsync();
        if (accountId == Guid.Empty) return;
        var assignment = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
            && item.RoleKey == "resident" && item.ScopeType == 2
            && item.ScopeBuildingId == occupancy.BuildingId && item.ScopeApartmentId == occupancy.ApartmentId
            && item.RevokedAtUtc == null).ToListAsync();
        if (disabled)
        {
            foreach (var item in assignment)
            {
                item.RevokedAtUtc = now;
                item.RevokedByAccountId = actorId ?? accountId;
                item.RevocationReason = string.IsNullOrWhiteSpace(reason) ? "Resident access disabled" : reason.Trim();
            }
        }
        else if (assignment.Count == 0)
        {
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = occupancy.BuildingId, ScopeApartmentId = occupancy.ApartmentId,
                ValidFromUtc = now, GrantedAtUtc = now, GrantedByAccountId = actorId,
                GrantReason = "Resident access re-enabled"
            });
        }
        AddAudit(db, actorId, updatedBy, occupancy.BuildingId, occupancy.ApartmentId,
            disabled ? "resident.disable" : "resident.enable", new { occupancyId, reason }, now);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Revokes or restores the resident role for every active occupant of an apartment.
    /// Used when an apartment/floor is soft-deleted or restored so that its login contexts
    /// disappear and come back together with the structure record.
    /// </summary>
    public async Task SetApartmentAccessAsync(
        string buildingId, string apartmentId, bool disabled, string? reason, string updatedBy)
    {
        var residents = await GetByApartmentAsync(buildingId, apartmentId);
        foreach (var resident in residents)
            await SetDisabledAsync(resident.Id, disabled, reason, updatedBy);
    }

    /// <summary>Moves an existing person to another apartment in the same building without replacing the person or account.</summary>
    public async Task<Guid> MoveAsync(string occupancyId, string targetApartmentId, string movedBy)
    {
        if (!Guid.TryParse(occupancyId, out var parsedOccupancyId))
            throw new ArgumentException("A valid occupancy identifier is required.");
        if (string.IsNullOrWhiteSpace(targetApartmentId))
            throw new ArgumentException("A target apartment is required.");

        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(movedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var current = await db.ApartmentOccupancies.SingleOrDefaultAsync(item => item.OccupancyId == parsedOccupancyId)
            ?? throw new InvalidOperationException("resident-occupancy-not-found");
        if (current.ValidToUtc.HasValue && current.ValidToUtc <= now)
            throw new InvalidOperationException("resident-occupancy-not-active");
        if (!await db.Apartments.AnyAsync(item => item.BuildingId == current.BuildingId && item.Id == targetApartmentId))
            throw new InvalidOperationException("target-apartment-not-found");
        if (string.Equals(current.ApartmentId, targetApartmentId, StringComparison.Ordinal))
            return current.OccupancyId;

        var targetOccupancy = await db.ApartmentOccupancies.SingleOrDefaultAsync(item =>
            item.PersonId == current.PersonId && item.BuildingId == current.BuildingId
            && item.ApartmentId == targetApartmentId && item.ValidFromUtc <= now
            && (item.ValidToUtc == null || item.ValidToUtc > now));
        if (targetOccupancy is null)
        {
            if (current.IsPrimary)
            {
                var otherPrimary = await db.ApartmentOccupancies.Where(item => item.BuildingId == current.BuildingId
                    && item.ApartmentId == targetApartmentId && item.IsPrimary && item.ValidToUtc == null).ToListAsync();
                foreach (var item in otherPrimary) item.IsPrimary = false;
            }
            targetOccupancy = new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = current.BuildingId, ApartmentId = targetApartmentId,
                PersonId = current.PersonId, OccupancyType = current.OccupancyType, IsPrimary = current.IsPrimary,
                ValidFromUtc = now, RecordedAtUtc = now, RecordedByAccountId = actorId
            };
            db.ApartmentOccupancies.Add(targetOccupancy);
        }

        current.ValidToUtc = now;
        var account = await db.UserAccounts.SingleOrDefaultAsync(item => item.PersonId == current.PersonId);
        if (account is not null)
        {
            var oldScopes = await db.UserRoleAssignments.Where(item => item.AccountId == account.AccountId
                && item.RoleKey == "resident" && item.ScopeBuildingId == current.BuildingId
                && item.ScopeApartmentId == current.ApartmentId && item.RevokedAtUtc == null).ToListAsync();
            foreach (var assignment in oldScopes)
            {
                assignment.RevokedAtUtc = now;
                assignment.RevokedByAccountId = actorId ?? account.AccountId;
                assignment.RevocationReason = "Resident occupancy moved";
            }

            var targetScopeExists = await db.UserRoleAssignments.AnyAsync(item => item.AccountId == account.AccountId
                && item.RoleKey == "resident" && item.ScopeType == 2
                && item.ScopeBuildingId == current.BuildingId && item.ScopeApartmentId == targetApartmentId
                && item.RevokedAtUtc == null && item.ValidFromUtc <= now
                && (item.ValidToUtc == null || item.ValidToUtc > now));
            if (!targetScopeExists)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = account.AccountId, RoleKey = "resident",
                    ScopeType = 2, ScopeBuildingId = current.BuildingId, ScopeApartmentId = targetApartmentId,
                    ValidFromUtc = now, GrantedAtUtc = now, GrantedByAccountId = actorId,
                    GrantReason = "Resident occupancy moved"
                });
            }
        }

        AddAudit(db, actorId, movedBy, current.BuildingId, targetApartmentId, "resident.occupancy.move",
            new { personId = current.PersonId, accountId = account?.AccountId,
                fromOccupancyId = current.OccupancyId, toOccupancyId = targetOccupancy.OccupancyId,
                fromApartmentId = current.ApartmentId, toApartmentId = targetApartmentId }, now);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return targetOccupancy.OccupancyId;
    }
}
