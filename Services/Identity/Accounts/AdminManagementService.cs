using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Creates and manages administrator accounts using only canonical target identity tables.</summary>
public sealed partial class AdminManagementService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IPasswordHasher _hasher;
    private readonly SessionRevalidator? _sessionRevalidator;
    private readonly ITenantMembershipProvisioner _tenantMemberships;

    public AdminManagementService(
        IDbContextFactory<AppDbContext> factory,
        IPasswordHasher hasher,
        ITenantMembershipProvisioner tenantMemberships,
        SessionRevalidator? sessionRevalidator = null)
    {
        _factory = factory;
        _hasher = hasher;
        _tenantMemberships = tenantMemberships;
        _sessionRevalidator = sessionRevalidator;
    }

    private static AppUserDoc Map(UserAccountEntity account, PersonEntity person,
        List<string> buildings, List<string> permissions, bool adminActive) => new()
    {
        Uid = account.AccountId.ToString("D"),
        Email = account.NormalizedEmail ?? person.PrimaryEmail ?? "",
        Name = person.DisplayName,
        Phone = person.PrimaryPhone ?? "",
        Whatsapp = person.Whatsapp ?? "",
        PhotoUrl = person.PhotoUrl ?? "",
        Role = "admin",
        BuildingIds = buildings,
        Disabled = !adminActive,
        IsActive = adminActive,
        Permissions = permissions,
        LastLoginAt = account.LastLoginAtUtc?.ToString("o"),
        CreatedAt = account.CreatedAtUtc.ToString("o")
    };

    private static List<string> NormalizePermissions(IEnumerable<string>? permissions) =>
        (permissions ?? Array.Empty<string>()).Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(value => value.Trim()).Distinct(StringComparer.Ordinal).ToList();

    private static bool IsValidPin(string? pin) =>
        !string.IsNullOrWhiteSpace(pin) && pin.Length is >= 6 and <= 12 && pin.All(char.IsDigit);

    private static void AddPermissionOverrides(AppDbContext db, Guid accountId,
        IEnumerable<string> buildingIds, IReadOnlyCollection<string> selectedPermissions,
        Guid? actorId, DateTime now)
    {
        var buildings = buildingIds.Distinct(StringComparer.Ordinal).ToArray();
        var permissionKeys = AdminPermissions.All.Distinct(StringComparer.Ordinal).ToArray();
        var old = db.AccountPermissionOverrides.Where(item => item.AccountId == accountId
            && item.ScopeType == 1 && item.ScopeBuildingId != null
            && buildings.Contains(item.ScopeBuildingId) && permissionKeys.Contains(item.PermissionKey)
            && item.RevokedAtUtc == null).ToList();
        foreach (var item in old)
        {
            item.RevokedAtUtc = now;
            item.RevokedByAccountId = actorId;
            item.RevocationReason = "Administrator permission profile replaced";
        }
        foreach (var buildingId in buildings)
        foreach (var permission in permissionKeys)
        {
            db.AccountPermissionOverrides.Add(new AccountPermissionOverrideEntity
            {
                OverrideId = Guid.NewGuid(),
                AccountId = accountId,
                PermissionKey = permission,
                Effect = selectedPermissions.Contains(permission, StringComparer.Ordinal) ? (byte)1 : (byte)0,
                ScopeType = 1,
                ScopeBuildingId = buildingId,
                ValidFromUtc = now,
                GrantedAtUtc = now,
                GrantedByAccountId = actorId,
                GrantReason = "Administrator permission profile"
            });
        }
    }
}
