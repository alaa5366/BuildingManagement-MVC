using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>Identities and scopes seeded for the S06 mobile-endpoint coverage tests.</summary>
public sealed record MobileCoverageS06Actors(
    Guid SuperAdminId, Guid AdminId, Guid ResidentId, Guid TenantId,
    string BuildingId, string ApartmentId, Guid PlanId)
{
    /// <summary>Security stamp shared by every seeded account.</summary>
    public const string Stamp = "s06-stamp";
    /// <summary>The single seeded building identifier.</summary>
    public const string Building = "bld-s06";
    /// <summary>The single seeded apartment identifier.</summary>
    public const string Apartment = "apt-s06";
}

/// <summary>
/// Seeds the EF InMemory database used by the S06 coverage host: three accounts
/// (SuperAdmin, building admin, resident), one active tenant with an active subscription,
/// a building/apartment scope and the target-authorization grants the endpoints evaluate.
/// </summary>
public static class MobileCoverageS06Seed
{
    /// <summary>Permissions granted to the seeded SuperAdmin.</summary>
    public static readonly string[] SuperAdminPermissions =
    [
        "buildings.manage", "settings.manage.global", "settings.manage.building",
        "backup.view", "backup.create", "backup.restore", "backup.download", "backup.delete",
        "polls.manage", "audit.view.all", "system.health.view", "system.logs.view"
    ];

    /// <summary>Permissions granted to the seeded building administrator.</summary>
    public static readonly string[] AdminPermissions = ["settings.manage.building", "polls.manage"];

    /// <summary>Seeds the canonical fixture and returns the created identifiers.</summary>
    public static async Task<MobileCoverageS06Actors> SeedAsync(AppDbContext db, Guid? tenantId = null)
    {
        var now = DateTime.UtcNow;
        var tenant = tenantId ?? Guid.NewGuid();
        var planId = Guid.NewGuid();
        var superAdmin = Guid.NewGuid();
        var admin = Guid.NewGuid();
        var resident = Guid.NewGuid();
        var superAdminPerson = Guid.NewGuid();
        var adminPerson = Guid.NewGuid();
        var residentPerson = Guid.NewGuid();

        db.Persons.AddRange(
            new PersonEntity { PersonId = superAdminPerson, DisplayName = "S06 SuperAdmin", CreatedAtUtc = now },
            new PersonEntity { PersonId = adminPerson, DisplayName = "S06 Admin", CreatedAtUtc = now },
            new PersonEntity
            {
                PersonId = residentPerson, DisplayName = "S06 Resident",
                PrimaryPhone = "+201000006060", CreatedAtUtc = now
            });
        db.UserAccounts.AddRange(
            new UserAccountEntity
            {
                AccountId = superAdmin, PersonId = superAdminPerson, AccountStatus = 1,
                SecurityStamp = MobileCoverageS06Actors.Stamp,
                NormalizedEmail = MobileCoverageS06Host.SuperAdminEmail.ToUpperInvariant(), CreatedAtUtc = now
            },
            new UserAccountEntity
            {
                AccountId = admin, PersonId = adminPerson, AccountStatus = 1,
                SecurityStamp = MobileCoverageS06Actors.Stamp, CreatedAtUtc = now
            },
            new UserAccountEntity
            {
                AccountId = resident, PersonId = residentPerson, AccountStatus = 1,
                SecurityStamp = MobileCoverageS06Actors.Stamp, CreatedAtUtc = now
            });

        foreach (var role in new[] { "superadmin", "admin", "resident" })
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = role, DisplayName = role, IsActive = true, IsSystemRole = true
            });
        AddGrant(db, superAdmin, "superadmin", AuthorizationScopeType.System, null, null, now);
        AddGrant(db, admin, "admin", AuthorizationScopeType.Building, MobileCoverageS06Actors.Building, null, now);
        AddGrant(db, resident, "resident", AuthorizationScopeType.Apartment,
            MobileCoverageS06Actors.Building, MobileCoverageS06Actors.Apartment, now);
        foreach (var permission in SuperAdminPermissions)
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "superadmin", PermissionKey = permission, Effect = (byte)AuthorizationEffect.Allow
            });
        foreach (var permission in AdminPermissions)
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "admin", PermissionKey = permission, Effect = (byte)AuthorizationEffect.Allow
            });
        db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
        {
            AccountId = superAdmin, IsEnabled = true, EnrolledAtUtc = now, UpdatedAtUtc = now
        });

        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenant, TenantKey = "S06-TENANT", Name = "S06 Tenant",
            Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.TenantMemberships.AddRange(
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = tenant, AccountId = admin,
                Role = TenantMembershipRole.Administrator, Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now, JoinedAtUtc = now
            },
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = tenant, AccountId = resident,
                Role = TenantMembershipRole.Viewer, Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now, JoinedAtUtc = now
            });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = tenant, PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = SubscriptionStatus.Active,
            StartedAtUtc = now.AddDays(-1), CurrentPeriodStartUtc = now.AddDays(-1),
            CurrentPeriodEndUtc = now.AddDays(30), CreatedAtUtc = now
        });
        db.PlanFeatures.Add(new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "polls", IsEnabled = true
        });

        db.Buildings.Add(new BuildingEntity
        {
            Id = MobileCoverageS06Actors.Building, BuildingNumber = "S06-1", Name = "S06 Tower",
            TenantId = tenant, CreatedAt = now
        });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = MobileCoverageS06Actors.Building, Id = MobileCoverageS06Actors.Apartment,
            Number = 101, Label = "A-101", FloorId = "floor-s06", Language = "ar"
        });
        db.BuildingSettings.Add(new BuildingSettingsEntity
        {
            BuildingId = MobileCoverageS06Actors.Building, DisplayName = "S06 Tower",
            Address = "S06 Street", WhatsappNumber = "01000000000",
            InvoiceDayOfMonth = 5, ExpenseDistribution = "equal", VotingQuorumPercent = 50,
            Currency = "EGP", UpdatedAt = now, UpdatedBy = "seed"
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = MobileCoverageS06Actors.Building,
            ApartmentId = MobileCoverageS06Actors.Apartment, PersonId = residentPerson,
            OccupancyType = 1, IsPrimary = true, ValidFromUtc = now.AddDays(-1),
            RecordedAtUtc = now.AddDays(-1)
        });

        db.Languages.AddRange(
            new LanguageEntity
            {
                CultureCode = "ar", EnglishName = "Arabic", NativeName = "العربية", Direction = "rtl",
                IsEnabled = true, IsDefault = true, SortOrder = 0
            },
            new LanguageEntity
            {
                CultureCode = "en", EnglishName = "English", NativeName = "English", Direction = "ltr",
                FallbackCulture = "ar", IsEnabled = true, SortOrder = 1
            });

        await db.SaveChangesAsync();
        return new MobileCoverageS06Actors(superAdmin, admin, resident, tenant,
            MobileCoverageS06Actors.Building, MobileCoverageS06Actors.Apartment, planId);
    }

    private static void AddGrant(AppDbContext db, Guid accountId, string role, AuthorizationScopeType scope,
        string? buildingId, string? apartmentId, DateTime now) =>
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = role,
            ScopeType = (byte)scope, ScopeBuildingId = buildingId, ScopeApartmentId = apartmentId,
            ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
        });
}
