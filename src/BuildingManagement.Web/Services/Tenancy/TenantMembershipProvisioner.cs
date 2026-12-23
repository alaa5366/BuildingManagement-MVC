using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// The tenant boundary exposed to the other service areas (Identity, Finance):
/// ensuring accounts created inside a tenant-owned building get their SaaS membership.
/// Other areas must depend on this interface, never on the Tenancy implementation.
/// </summary>
public interface ITenantMembershipProvisioner
{
    /// <summary>
    /// Adds an active membership for the building's tenant when the account has none.
    /// Buildings without a tenant are left untouched; an existing active membership
    /// is never duplicated or escalated.
    /// </summary>
    Task EnsureForBuildingAsync(
        AppDbContext db,
        string buildingId,
        Guid accountId,
        TenantMembershipRole role,
        DateTime now,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Ensures accounts created inside a tenant-owned building also get the SaaS tenant
/// membership that sign-in requires. Tenant provisioning only seeds memberships for
/// accounts that exist at that moment; residents and administrators added afterwards
/// would otherwise authenticate successfully but be rejected when their building
/// scope is resolved against the tenant.
/// </summary>
internal sealed class TenantMembershipProvisioner : ITenantMembershipProvisioner
{
    /// <inheritdoc />
    public async Task EnsureForBuildingAsync(
        AppDbContext db,
        string buildingId,
        Guid accountId,
        TenantMembershipRole role,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || accountId == Guid.Empty) return;

        var tenantId = await db.Buildings.AsNoTracking()
            .Where(building => building.Id == buildingId)
            .Select(building => building.TenantId)
            .SingleOrDefaultAsync(cancellationToken);
        if (!tenantId.HasValue) return;

        var hasActiveMembership = await db.TenantMemberships.AnyAsync(
            membership => membership.TenantId == tenantId.Value
                && membership.AccountId == accountId
                && membership.Status == TenantMembershipStatus.Active,
            cancellationToken);
        if (hasActiveMembership) return;

        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(),
            TenantId = tenantId.Value,
            AccountId = accountId,
            Role = role,
            Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now,
            JoinedAtUtc = now
        });
    }
}
