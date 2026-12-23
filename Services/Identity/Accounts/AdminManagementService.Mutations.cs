using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Administrator updates, permissions and lifecycle changes.</summary>
public sealed partial class AdminManagementService
{

    /// <summary> Updates account or operational data through UpdateAdminAsync. </summary>
    public async Task UpdateAdminAsync(
        string uid, string name, string phone, List<string> permissions, bool isActive, string updatedBy)
    {
        if (!Guid.TryParse(uid, out var accountId)) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var displayName = (name ?? "").Trim();
        var normalizedPhone = AuthHelpers.NormalizePhone(phone);
        if (displayName.Length is < 2 or > 160 || string.IsNullOrWhiteSpace(normalizedPhone))
            throw new ArgumentException("A valid administrator name and phone number are required.");

        var now = DateTime.UtcNow;
        var grantedBy = Guid.TryParse(updatedBy, out var actorId) ? actorId : (Guid?)null;
        var selectedPermissions = NormalizePermissions(permissions);
        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var account = await db.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == accountId);
        var person = account is null ? null : await db.Persons.SingleOrDefaultAsync(item => item.PersonId == account.PersonId);
        if (account is null || person is null) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));

        var assignments = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
            && (item.RoleKey == "admin" || item.RoleKey == "building-admin") && item.ScopeType == 1
            && (item.RevokedAtUtc == null || item.RevocationReason == "Administrator account deactivated")
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)).ToListAsync();
        if (assignments.Count == 0) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));

        // Multiple people may legitimately share a contact phone. This update is scoped
        // to the selected account/person and never merges or rewrites another identity.
        person.DisplayName = displayName;
        person.PrimaryPhone = normalizedPhone;
        person.Whatsapp = normalizedPhone;
        person.UpdatedAtUtc = now;
        foreach (var assignment in assignments)
        {
            if (isActive && assignment.RevokedAtUtc != null
                && assignment.RevocationReason == "Administrator account deactivated")
            {
                assignment.RevokedAtUtc = null;
                assignment.RevokedByAccountId = null;
                assignment.RevocationReason = null;
            }
            else if (!isActive && assignment.RevokedAtUtc == null)
            {
                assignment.RevokedAtUtc = now;
                assignment.RevokedByAccountId = grantedBy;
                assignment.RevocationReason = "Administrator account deactivated";
            }
        }
        var hasOtherActiveRole = await db.UserRoleAssignments.AnyAsync(item =>
            item.AccountId == accountId
            && item.RoleKey != "admin" && item.RoleKey != "building-admin"
            && item.RevokedAtUtc == null && item.ValidFromUtc <= now
            && (item.ValidToUtc == null || item.ValidToUtc > now));
        var hasActiveAdminRole = isActive;
        account.AccountStatus = hasActiveAdminRole || hasOtherActiveRole ? (byte)1 : (byte)0;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        var buildings = assignments.Select(item => item.ScopeBuildingId!).Distinct(StringComparer.Ordinal).ToArray();
        AddPermissionOverrides(db, accountId, buildings, selectedPermissions, grantedBy, now);
        db.AuditEvents.Add(CreateAudit(grantedBy, updatedBy, buildings.FirstOrDefault(), "admin.update",
            accountId.ToString("D"), new { accountId, isActive, permissions = selectedPermissions }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        _sessionRevalidator?.InvalidateAdmin(uid);
    }

    /// <summary> Updates account or operational data through ChangePinAsync. </summary>
    public async Task ChangePinAsync(string uid, string newPin, string updatedBy)
    {
        if (!Guid.TryParse(uid, out var accountId) || !IsValidPin(newPin))
            throw new ArgumentException("A valid account and 6 to 12 digit PIN are required.");
        var now = DateTime.UtcNow;
        await using var db = await _factory.CreateDbContextAsync();
        var account = await db.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == accountId)
            ?? throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var oldCredentials = await db.UserCredentials.Where(item => item.AccountId == accountId
            && item.CredentialType == 0 && item.RevokedAtUtc == null).ToListAsync();
        foreach (var old in oldCredentials) old.RevokedAtUtc = now;
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = 0,
            CredentialHash = _hasher.HashPin(newPin), HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = now
        });
        account.MustChangePin = false;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        db.AuditEvents.Add(CreateAudit(Guid.TryParse(updatedBy, out var actorId) ? actorId : null,
            updatedBy, null, "admin.change_pin", accountId.ToString("D"), new { accountId }, now));
        await db.SaveChangesAsync();
        _sessionRevalidator?.InvalidateAdmin(uid);
    }

    /// <summary> Performs the DeactivateAsync operation. </summary>
    public Task DeactivateAsync(string uid, string updatedBy) => SetStatusAsync(uid, false, updatedBy);
    /// <summary> Performs the ActivateAsync operation. </summary>
    public Task ActivateAsync(string uid, string updatedBy) => SetStatusAsync(uid, true, updatedBy);

    private async Task SetStatusAsync(string uid, bool activate, string updatedBy)
    {
        if (!Guid.TryParse(uid, out var accountId)) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var now = DateTime.UtcNow;
        await using var db = await _factory.CreateDbContextAsync();
        var account = await db.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == accountId)
            ?? throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var assignments = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
            && (item.RoleKey == "admin" || item.RoleKey == "building-admin") && item.ScopeType == 1
            && (item.RevokedAtUtc == null || item.RevocationReason == "Administrator account deactivated")
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now)).ToListAsync();
        if (assignments.Count == 0)
            throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var actorId = Guid.TryParse(updatedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        foreach (var assignment in assignments)
        {
            if (activate && assignment.RevokedAtUtc != null)
            {
                assignment.RevokedAtUtc = null;
                assignment.RevokedByAccountId = null;
                assignment.RevocationReason = null;
            }
            else if (!activate && assignment.RevokedAtUtc == null)
            {
                assignment.RevokedAtUtc = now;
                assignment.RevokedByAccountId = actorId;
                assignment.RevocationReason = "Administrator account deactivated";
            }
        }
        var hasOtherActiveRole = await db.UserRoleAssignments.AnyAsync(item => item.AccountId == accountId
            && item.RoleKey != "admin" && item.RoleKey != "building-admin"
            && item.RevokedAtUtc == null && item.ValidFromUtc <= now
            && (item.ValidToUtc == null || item.ValidToUtc > now));
        account.AccountStatus = activate || hasOtherActiveRole ? (byte)1 : (byte)0;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        db.AuditEvents.Add(CreateAudit(actorId,
            updatedBy, null, activate ? "admin.activate" : "admin.deactivate",
            accountId.ToString("D"), new { accountId }, now));
        await db.SaveChangesAsync();
        _sessionRevalidator?.InvalidateAdmin(uid);
    }

    /// <summary> Removes or revokes data through DeleteAsync. </summary>
    public async Task DeleteAsync(string uid, string deletedBy)
    {
        if (!Guid.TryParse(uid, out var accountId)) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(deletedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable);
        var account = await db.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == accountId)
            ?? throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        var assignments = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
            && (item.RoleKey == "admin" || item.RoleKey == "building-admin")
            && (item.RevokedAtUtc == null || item.RevocationReason == "Administrator account deactivated"))
            .ToListAsync();
        if (assignments.Count == 0) throw new InvalidOperationException(Loc.T("The_Admin_Does_Not_Exist"));
        foreach (var assignment in assignments)
        {
            assignment.RevokedAtUtc = now;
            assignment.RevokedByAccountId = actorId;
            assignment.RevocationReason = "Administrator access removed";
        }
        var hasOtherActiveRole = await db.UserRoleAssignments.AnyAsync(item => item.AccountId == accountId
            && item.RoleKey != "admin" && item.RoleKey != "building-admin" && item.RevokedAtUtc == null
            && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now));
        if (!hasOtherActiveRole) account.AccountStatus = 0;
        account.SecurityStamp = Guid.NewGuid().ToString("N");
        db.AuditEvents.Add(CreateAudit(actorId, deletedBy, null, "admin.delete",
            accountId.ToString("D"), new { accountId, accessRevoked = true, hardDelete = false }, now));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        _sessionRevalidator?.InvalidateAdmin(uid);
    }

    /// <summary> Updates account or operational data through SyncPermissionsAsync. </summary>
    public async Task SyncPermissionsAsync(string uid, List<string> permissions, string updatedBy)
    {
        if (!Guid.TryParse(uid, out var accountId)) return;
        var now = DateTime.UtcNow;
        var actorId = Guid.TryParse(updatedBy, out var parsedActor) ? parsedActor : (Guid?)null;
        await using var db = await _factory.CreateDbContextAsync();
        var buildings = await db.UserRoleAssignments.Where(item => item.AccountId == accountId
            && (item.RoleKey == "admin" || item.RoleKey == "building-admin") && item.RevokedAtUtc == null && item.ScopeBuildingId != null)
            .Select(item => item.ScopeBuildingId!).Distinct().ToArrayAsync();
        if (buildings.Length == 0) return;
        AddPermissionOverrides(db, accountId, buildings, NormalizePermissions(permissions), actorId, now);
        db.AuditEvents.Add(CreateAudit(actorId, updatedBy, buildings.FirstOrDefault(), "admin.sync_permissions",
            accountId.ToString("D"), new { accountId, count = permissions?.Count ?? 0 }, now));
        await db.SaveChangesAsync();
        _sessionRevalidator?.InvalidateAdmin(uid);
    }
}
