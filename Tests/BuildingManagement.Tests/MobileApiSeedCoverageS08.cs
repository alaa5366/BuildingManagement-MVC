using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Seeds the canonical identity rows (persons, accounts, role grants and scope
/// assignments) that the mobile endpoints authorize against, into the in-memory
/// database owned by <see cref="MobileApiCoverageS08Factory"/>.
/// </summary>
public static partial class MobileApiSeedCoverageS08
{
    /// <summary>Identifiers of a seeded platform SuperAdmin.</summary>
    public sealed record SuperAdminSeed(Guid AccountId, Guid PersonId, string SecurityStamp);

    /// <summary>Identifiers of a seeded building administrator.</summary>
    public sealed record AdminSeed(Guid AccountId, Guid PersonId, string SecurityStamp);

    /// <summary>Identifiers of a seeded resident.</summary>
    public sealed record ResidentSeed(Guid AccountId, Guid PersonId, string SecurityStamp, string Phone);

    private static DateTime Now => DateTime.UtcNow;

    /// <summary>Creates a valid SuperAdmin bearer token for a seeded SuperAdmin.</summary>
    public static string CreateSuperAdminToken(
        this MobileApiCoverageS08Factory factory, SuperAdminSeed seed,
        bool impersonated = false, bool includeAccountId = true) =>
        factory.CreateToken(seed.AccountId, "superadmin",
            email: MobileApiCoverageS08Factory.SuperAdminEmail, securityStamp: seed.SecurityStamp,
            mfaVerifiedAt: DateTimeOffset.UtcNow, impersonated: impersonated,
            includeAccountId: includeAccountId);

    private static void EnsureRole(AppDbContext db, string roleKey)
    {
        if (db.RoleDefinitions.Any(item => item.RoleKey == roleKey)) return;
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = roleKey,
            DisplayName = roleKey,
            IsSystemRole = true,
            IsActive = true
        });
    }

    /// <summary>Seeds an allow-listed SuperAdmin with a global role grant.</summary>
    public static async Task<SuperAdminSeed> SeedSuperAdminAsync(
        this MobileApiCoverageS08Factory factory,
        bool grantManageAdmins = true,
        bool mfaEnabled = true)
    {
        await using var db = factory.CreateDbContext();
        var now = Now;
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Coverage SuperAdmin",
            PrimaryEmail = MobileApiCoverageS08Factory.SuperAdminEmail,
            CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId,
            PersonId = personId,
            AccountStatus = 1,
            NormalizedEmail = MobileApiCoverageS08Factory.SuperAdminEmail.ToUpperInvariant(),
            SecurityStamp = stamp,
            CreatedAtUtc = now
        });
        EnsureRole(db, "superadmin");
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "superadmin",
            ScopeType = 0,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        if (grantManageAdmins)
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "superadmin",
                PermissionKey = AdminPermissions.ManageAdmins,
                Effect = 1
            });
        if (mfaEnabled)
            db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
            {
                AccountId = accountId,
                IsEnabled = true,
                EnrolledAtUtc = now.AddDays(-1)
            });
        await db.SaveChangesAsync();
        return new SuperAdminSeed(accountId, personId, stamp);
    }

    /// <summary>Seeds an active tenant.</summary>
    public static async Task<Guid> SeedTenantAsync(
        this MobileApiCoverageS08Factory factory, string name = "Coverage Tenant")
    {
        await using var db = factory.CreateDbContext();
        var tenantId = Guid.NewGuid();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "coverage-" + tenantId.ToString("N")[..8],
            Name = name,
            Status = TenantStatus.Active,
            CreatedAtUtc = Now
        });
        await db.SaveChangesAsync();
        return tenantId;
    }

    /// <summary>Seeds a building, optionally owned by a tenant.</summary>
    public static async Task<string> SeedBuildingAsync(
        this MobileApiCoverageS08Factory factory,
        Guid? tenantId = null,
        string name = "Coverage Tower",
        string buildingNumber = "BLD-08")
    {
        await using var db = factory.CreateDbContext();
        var buildingId = Guid.NewGuid().ToString("N");
        db.Buildings.Add(new BuildingEntity
        {
            Id = buildingId,
            Name = name,
            BuildingNumber = buildingNumber,
            TenantId = tenantId,
            CreatedAt = Now
        });
        await db.SaveChangesAsync();
        return buildingId;
    }

    /// <summary>Seeds a floor and an apartment inside a building.</summary>
    public static async Task<string> SeedApartmentAsync(
        this MobileApiCoverageS08Factory factory,
        string buildingId,
        int number = 1,
        decimal monthlyFee = 500m,
        string label = "A-1",
        string owner = "Coverage Owner",
        string phone = "+201000000008")
    {
        await using var db = factory.CreateDbContext();
        var floorId = Guid.NewGuid().ToString("N");
        var apartmentId = Guid.NewGuid().ToString("N");
        db.Floors.Add(new FloorEntity { BuildingId = buildingId, Id = floorId, Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = buildingId,
            Id = apartmentId,
            FloorId = floorId,
            Number = number,
            Label = label,
            MonthlyFee = monthlyFee,
            Owner = owner,
            Phone = phone
        });
        await db.SaveChangesAsync();
        return apartmentId;
    }

    /// <summary>Seeds a tenant membership for an account.</summary>
    public static async Task SeedTenantMembershipAsync(
        this MobileApiCoverageS08Factory factory, Guid tenantId, Guid accountId,
        TenantMembershipRole role = TenantMembershipRole.Administrator)
    {
        await using var db = factory.CreateDbContext();
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(),
            TenantId = tenantId,
            AccountId = accountId,
            Role = role,
            Status = TenantMembershipStatus.Active,
            CreatedAtUtc = Now,
            JoinedAtUtc = Now
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Seeds an active building administrator with a building-scoped grant.</summary>
    public static async Task<AdminSeed> SeedAdminAsync(
        this MobileApiCoverageS08Factory factory, string buildingId, Guid? tenantId = null,
        string? permission = null)
    {
        await using var db = factory.CreateDbContext();
        var now = Now;
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Coverage Admin",
            PrimaryPhone = "+201000000088",
            CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId,
            PersonId = personId,
            AccountStatus = 1,
            SecurityStamp = stamp,
            CreatedAtUtc = now
        });
        EnsureRole(db, "admin");
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "admin",
            ScopeType = 1,
            ScopeBuildingId = buildingId,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        if (permission is not null)
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "admin",
                PermissionKey = permission,
                Effect = 1
            });
        if (tenantId is not null)
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = tenantId.Value,
                AccountId = accountId,
                Role = TenantMembershipRole.Administrator,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now
            });
        await db.SaveChangesAsync();
        return new AdminSeed(accountId, personId, stamp);
    }
}
