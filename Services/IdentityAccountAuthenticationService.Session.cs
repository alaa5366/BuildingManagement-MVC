using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Shared session revalidation and role-context lifecycle checks.</summary>
public sealed partial class IdentityAccountAuthenticationService
{
    /// <summary>Revalidates the selected role scope, account state, and security stamp immediately before issuing a session.</summary>
    public async Task<bool> IsRoleContextStillAuthorizedAsync(
        AuthResult context, CancellationToken cancellationToken = default)
    {
        if (!context.Success || !context.UsesTargetIdentity ||
            !Guid.TryParse(context.Uid, out var accountId) ||
            string.IsNullOrWhiteSpace(context.SecurityStamp))
            return false;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var account = await (
            from userAccount in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on userAccount.PersonId equals person.PersonId
            where userAccount.AccountId == accountId
            select new
            {
                userAccount.AccountStatus,
                userAccount.SecurityStamp,
                userAccount.NormalizedEmail,
                userAccount.PersonId,
                person.IsArchived
            }).SingleOrDefaultAsync(cancellationToken);

        if (account == null || account.AccountStatus != 1 || account.IsArchived ||
            !string.Equals(account.SecurityStamp, context.SecurityStamp, StringComparison.Ordinal))
            return false;

        var now = DateTime.UtcNow;
        if (context.Role == "tenantbilling")
        {
            if (!context.TenantId.HasValue || string.IsNullOrWhiteSpace(context.TenantRole)) return false;
            return await (
                from membership in db.TenantMemberships.AsNoTracking()
                join tenant in db.Tenants.AsNoTracking() on membership.TenantId equals tenant.TenantId
                where membership.AccountId == accountId && membership.TenantId == context.TenantId.Value
                    && membership.Status == TenantMembershipStatus.Active && membership.Role.ToString() == context.TenantRole
                    && tenant.Status == TenantStatus.Active
                select membership.MembershipId).AnyAsync(cancellationToken);
        }

        if (context.Role == "resident")
        {
            var buildingId = context.BuildingIds.SingleOrDefault();
            var apartmentId = context.ApartmentId;
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
                return false;

            var hasActiveOccupancy = await db.ApartmentOccupancies.AsNoTracking().AnyAsync(item =>
                item.PersonId == account.PersonId
                && item.BuildingId == buildingId && item.ApartmentId == apartmentId
                && item.ValidFromUtc <= now && (item.ValidToUtc == null || item.ValidToUtc > now),
                cancellationToken);
            if (!hasActiveOccupancy) return false;

            return await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId && assignment.RoleKey == "resident"
                    && definition.IsActive && assignment.RevokedAtUtc == null
                    && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                    && ((assignment.ScopeType == 1 && assignment.ScopeBuildingId == buildingId
                            && assignment.ScopeApartmentId == null) ||
                        (assignment.ScopeType == 2 && assignment.ScopeBuildingId == buildingId
                            && assignment.ScopeApartmentId == apartmentId))
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        }

        if (context.Role == "superadmin")
        {
            var email = context.Email?.Trim();
            if (!SuperAdminIdentityPolicy.IsEmailAllowed(email) ||
                !string.Equals(account.NormalizedEmail, email!.ToUpperInvariant(), StringComparison.Ordinal))
                return false;

            return await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId && assignment.RoleKey == "superadmin"
                    && definition.IsActive && assignment.ScopeType == 0
                    && assignment.ScopeBuildingId == null && assignment.ScopeApartmentId == null
                    && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
        }

        if (context.Role != "admin" || context.BuildingIds.Count == 0)
            return false;

        foreach (var buildingId in context.BuildingIds.Distinct(StringComparer.Ordinal))
        {
            var hasAdminGrant = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join definition in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals definition.RoleKey
                where assignment.AccountId == accountId
                    && (assignment.RoleKey == "admin" || assignment.RoleKey == "building-admin")
                    && definition.IsActive && assignment.ScopeType == 1
                    && assignment.ScopeBuildingId == buildingId && assignment.ScopeApartmentId == null
                    && assignment.RevokedAtUtc == null && assignment.ValidFromUtc <= now
                    && (assignment.ValidToUtc == null || assignment.ValidToUtc > now)
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
            if (!hasAdminGrant) return false;
        }
        return true;
    }
}
