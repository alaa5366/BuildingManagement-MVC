using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Supporting seed operations for the S08 mobile coverage tests: tenant plan
/// features, role permission grants and resident scope/phone-correction rows.
/// </summary>
public static partial class MobileApiSeedCoverageS08
{
    /// <summary>Grants one permission to a role (allow effect).</summary>
    public static async Task GrantRolePermissionAsync(
        this MobileApiCoverageS08Factory factory, string roleKey, string permissionKey)
    {
        await using var db = factory.CreateDbContext();
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = roleKey,
            PermissionKey = permissionKey,
            Effect = 1
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Seeds a pending resident phone correction request.</summary>
    public static async Task<Guid> SeedPhoneCorrectionRequestAsync(
        this MobileApiCoverageS08Factory factory, Guid personId, string buildingId,
        string apartmentId, string previousPhone = "+201000000099",
        string requestedPhone = "+201000000055")
    {
        await using var db = factory.CreateDbContext();
        var requestId = Guid.NewGuid();
        db.PersonPhoneChangeRequests.Add(new PersonPhoneChangeRequestEntity
        {
            RequestId = requestId,
            PersonId = personId,
            BuildingId = buildingId,
            ApartmentId = apartmentId,
            PreviousPhone = previousPhone,
            RequestedPhone = requestedPhone,
            Status = 0,
            RequestedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return requestId;
    }

    /// <summary>Adds another apartment scope (occupancy + resident grant) to a resident account.</summary>
    public static async Task AddResidentScopeAsync(
        this MobileApiCoverageS08Factory factory, Guid personId, Guid accountId,
        string buildingId, string apartmentId)
    {
        await using var db = factory.CreateDbContext();
        var now = DateTime.UtcNow;
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = buildingId,
            ApartmentId = apartmentId,
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = false,
            ValidFromUtc = now.AddDays(-1),
            RecordedAtUtc = now
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "resident",
            ScopeType = 2,
            ScopeBuildingId = buildingId,
            ScopeApartmentId = apartmentId,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Adds an active subscription whose plan includes the supplied features.</summary>
    public static async Task EnableTenantFeaturesAsync(
        this MobileApiCoverageS08Factory factory, Guid tenantId, params string[] features)
    {
        await using var db = factory.CreateDbContext();
        var now = DateTime.UtcNow;
        var planId = Guid.NewGuid();
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId,
            Code = "COVERAGE-" + planId.ToString("N")[..8],
            Name = "Coverage plan",
            CurrencyCode = "EGP",
            MonthlyPrice = 100m,
            AnnualPrice = 1000m,
            IsActive = true,
            CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(),
            TenantId = tenantId,
            PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Monthly,
            Status = SubscriptionStatus.Active,
            PriceAmount = 100m,
            CurrencyCode = "EGP",
            StartedAtUtc = now,
            CurrentPeriodStartUtc = now.AddDays(-1),
            CurrentPeriodEndUtc = now.AddDays(29),
            CreatedAtUtc = now
        });
        foreach (var feature in features)
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(),
                PlanId = planId,
                FeatureKey = feature,
                IsEnabled = true
            });
        await db.SaveChangesAsync();
    }

    /// <summary>Seeds an active resident occupying the supplied apartment.</summary>
    public static async Task<ResidentSeed> SeedResidentAsync(
        this MobileApiCoverageS08Factory factory,
        string buildingId,
        string apartmentId,
        Guid? tenantId = null,
        string phone = "+201000000099",
        string pin = "123456")
    {
        await using var db = factory.CreateDbContext();
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Coverage Resident",
            PrimaryPhone = phone,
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
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(),
            AccountId = accountId,
            CredentialType = 0,
            CredentialHash = new BcryptPasswordHasher().HashPin(pin),
            HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = now
        });
        EnsureRole(db, "resident");
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "resident",
            ScopeType = 2,
            ScopeBuildingId = buildingId,
            ScopeApartmentId = apartmentId,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = buildingId,
            ApartmentId = apartmentId,
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = true,
            ValidFromUtc = now.AddDays(-1),
            RecordedAtUtc = now
        });
        if (tenantId is not null)
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = tenantId.Value,
                AccountId = accountId,
                Role = TenantMembershipRole.Viewer,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now
            });
        await db.SaveChangesAsync();
        return new ResidentSeed(accountId, personId, stamp, phone);
    }
}
