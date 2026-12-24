using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Seeds the tenant, subscription, identity, role grants and open financial period the
/// S02 mobile finance endpoints need, using only EF InMemory.
/// </summary>
internal sealed class MobileFinanceSeedCoverageS02(string monthKey)
{
    private static readonly string[] FeatureKeys =
        ["expenses", "revenues", "wallet", "financial_categories", "reports"];

    private static readonly string[] AdminPermissionKeys =
    [
        "expense.read", "expense.post", "expense.reverse",
        "revenue.read", "revenue.post", "revenue.reverse",
        "categories.manage", "reports.view",
        "deposit.cancel", "deposit.reverse", "deposit.confirm"
    ];

    public Guid TenantId { get; } = Guid.NewGuid();
    public Guid AccountId { get; } = Guid.NewGuid();
    public Guid PeriodId { get; } = Guid.NewGuid();
    public Guid PlanId { get; } = Guid.NewGuid();
    public Guid SubscriptionId { get; } = Guid.NewGuid();
    public string SecurityStamp { get; } = Guid.NewGuid().ToString("N");
    public string MonthKey { get; } = monthKey;

    public void SeedBase(AppDbContext db)
    {
        const string buildingId = MobileFinanceTestHostCoverageS02.BuildingId;
        const string apartmentId = MobileFinanceTestHostCoverageS02.ApartmentId;
        var now = DateTime.UtcNow;
        var monthStart = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = TenantId, TenantKey = "S02-TENANT", Name = "S02 Tenant",
            Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = PlanId, Code = "S02-PLAN", Name = "S02 Plan", CurrencyCode = "EGP",
            MonthlyPrice = 100m, QuarterlyPrice = 300m, SemiAnnualPrice = 600m,
            AnnualPrice = 1000m, IsActive = true, CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = SubscriptionId, TenantId = TenantId, PlanId = PlanId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = SubscriptionStatus.Active,
            PriceAmount = 100m, CurrencyCode = "EGP", StartedAtUtc = now.AddDays(-10),
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(29),
            CreatedAtUtc = now
        });
        foreach (var feature in FeatureKeys)
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(), PlanId = PlanId, FeatureKey = feature, IsEnabled = true
            });
        db.Buildings.Add(new BuildingEntity
        {
            Id = buildingId, BuildingNumber = "S02-1", Name = "S02 Building",
            DataVersion = "1", TenantId = TenantId
        });
        db.BuildingSettings.Add(new BuildingSettingsEntity { BuildingId = buildingId, Currency = "EGP" });
        db.Floors.Add(new FloorEntity { Id = "f1", BuildingId = buildingId, Label = "Floor 1", SortOrder = 1 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = buildingId, Id = apartmentId, FloorId = "f1", Number = 1, Label = "Apt 1"
        });

        var personId = Guid.NewGuid();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "S02 Admin",
            PrimaryEmail = MobileFinanceTestHostCoverageS02.AdminEmail, CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = AccountId, PersonId = personId, AccountStatus = 1,
            NormalizedEmail = MobileFinanceTestHostCoverageS02.AdminEmail.ToUpperInvariant(),
            SecurityStamp = SecurityStamp, CreatedAtUtc = now
        });
        db.RoleDefinitions.AddRange(
            new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Admin", IsActive = true },
            new RoleDefinitionEntity { RoleKey = "building-admin", DisplayName = "Building admin", IsActive = true },
            new RoleDefinitionEntity { RoleKey = "superadmin", DisplayName = "Superadmin", IsActive = true });
        db.UserRoleAssignments.AddRange(
            Assignment("admin", scopeType: 1),
            Assignment("building-admin", scopeType: 1),
            Assignment("superadmin", scopeType: 0));
        foreach (var permission in AdminPermissionKeys)
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "admin", PermissionKey = permission, Effect = (byte)AuthorizationEffect.Allow
            });
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = "superadmin", PermissionKey = AdminPermissions.ManageBuildings,
            Effect = (byte)AuthorizationEffect.Allow
        });
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(), TenantId = TenantId, AccountId = AccountId,
            Role = TenantMembershipRole.Owner, Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now, JoinedAtUtc = now
        });
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = PeriodId, BuildingId = buildingId, PeriodKey = MonthKey,
            TimeZoneId = "UTC", Status = FinancialPeriodStatus.Open,
            StartsAtUtc = monthStart, EndsAtUtc = monthStart.AddMonths(1), CreatedAtUtc = now
        });

        UserRoleAssignmentEntity Assignment(string roleKey, byte scopeType) => new()
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = AccountId, RoleKey = roleKey,
            ScopeType = scopeType,
            ScopeBuildingId = scopeType == 0 ? null : buildingId,
            ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now
        };
    }
}
