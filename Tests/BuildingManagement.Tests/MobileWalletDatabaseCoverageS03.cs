using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// In-memory database for the S03 mobile wallet coverage tests. It seeds one active tenant
/// with a wallet/invoices plan, a building, and a resident plus an administrator account so
/// the real mobile authorizer can run without SQL Server.
/// </summary>
internal sealed class MobileWalletDatabaseCoverageS03 : IDbContextFactory<AppDbContext>
{
    public const string BuildingId = "B1";
    public const string ApartmentId = "A1";

    public DbContextOptions<AppDbContext> Options { get; }
    public Guid TenantId { get; } = Guid.NewGuid();
    public Guid PlanId { get; } = Guid.NewGuid();
    public Guid ResidentAccountId { get; } = Guid.NewGuid();
    public Guid ResidentPersonId { get; } = Guid.NewGuid();
    public Guid AdminAccountId { get; } = Guid.NewGuid();
    public Guid AdminPersonId { get; } = Guid.NewGuid();
    public string ResidentStamp { get; } = "resident-stamp";
    public string AdminStamp { get; } = "admin-stamp";

    public MobileWalletDatabaseCoverageS03()
    {
        Options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    public AppDbContext CreateDbContext() => new(Options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppDbContext(Options));

    public ClaimsPrincipal Resident(string? buildingId = BuildingId, string? apartmentId = ApartmentId) =>
        Principal(ResidentAccountId, "resident", ResidentStamp, buildingId, apartmentId);

    public ClaimsPrincipal Admin(string? buildingId = BuildingId) =>
        Principal(AdminAccountId, "admin", AdminStamp, buildingId, null);

    public ClaimsPrincipal Stranger(string role = "superadmin", string? buildingId = BuildingId) =>
        Principal(Guid.NewGuid(), role, "stranger-stamp", buildingId, null);

    private ClaimsPrincipal Principal(Guid accountId, string role, string stamp, string? buildingId, string? apartmentId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new(ClaimTypes.Role, role),
            new("securityStamp", stamp),
            new("tenant_id", TenantId.ToString("D")),
            new(ClaimTypes.Email, role + "@example.invalid"),
            new(ClaimTypes.Name, role)
        };
        if (buildingId is not null) claims.Add(new Claim("building_id", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartment_id", apartmentId));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    public async Task SeedAsync(params string[] features)
    {
        var now = DateTime.UtcNow;
        await using var db = new AppDbContext(Options);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = TenantId, TenantKey = "S03-" + Guid.NewGuid().ToString("N")[..8],
            Name = "S03 tenant", Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = PlanId, Code = "S03-" + Guid.NewGuid().ToString("N")[..8], Name = "S03 plan",
            CurrencyCode = "EGP", MonthlyPrice = 100m, AnnualPrice = 1000m, IsActive = true, CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = TenantId, PlanId = PlanId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = SubscriptionStatus.Active,
            PriceAmount = 100m, CurrencyCode = "EGP", StartedAtUtc = now,
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(29), CreatedAtUtc = now
        });
        foreach (var feature in features)
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(), PlanId = PlanId, FeatureKey = feature, IsEnabled = true
            });

        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId, BuildingNumber = "S03", Name = "S03 Building", DataVersion = "1", TenantId = TenantId
        });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "F1", Label = "Floor 1", SortOrder = 1 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, FloorId = "F1", Number = 7, Label = "Apt 7"
        });
        db.Persons.AddRange(
            new PersonEntity { PersonId = ResidentPersonId, DisplayName = "S03 resident", CreatedAtUtc = now },
            new PersonEntity { PersonId = AdminPersonId, DisplayName = "S03 admin", CreatedAtUtc = now });
        db.UserAccounts.AddRange(
            new UserAccountEntity
            {
                AccountId = ResidentAccountId, PersonId = ResidentPersonId, AccountStatus = 1,
                SecurityStamp = ResidentStamp, CreatedAtUtc = now
            },
            new UserAccountEntity
            {
                AccountId = AdminAccountId, PersonId = AdminPersonId, AccountStatus = 1,
                SecurityStamp = AdminStamp, CreatedAtUtc = now
            });
        db.TenantMemberships.AddRange(
            Membership(TenantId, ResidentAccountId, now),
            Membership(TenantId, AdminAccountId, now));
        db.RoleDefinitions.AddRange(
            new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsActive = true },
            new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Admin", IsActive = true });
        db.UserRoleAssignments.AddRange(
            new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = ResidentAccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = BuildingId, ScopeApartmentId = ApartmentId,
                ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
            },
            new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = AdminAccountId, RoleKey = "admin",
                ScopeType = 1, ScopeBuildingId = BuildingId,
                ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
            });
        db.RolePermissions.AddRange(
            new RolePermissionEntity { RoleKey = "admin", PermissionKey = "wallet.read", Effect = 1 },
            new RolePermissionEntity { RoleKey = "admin", PermissionKey = "deposit.read", Effect = 1 });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = ApartmentId,
            PersonId = ResidentPersonId, OccupancyType = 1, IsPrimary = true,
            ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now.AddDays(-1)
        });
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = Guid.NewGuid(), BuildingId = BuildingId,
            PeriodKey = now.ToString("yyyy-MM"), TimeZoneId = "Africa/Cairo",
            Status = FinancialPeriodStatus.Open,
            StartsAtUtc = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc),
            EndsAtUtc = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(1),
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Adds one payment deposit for the seeded period/apartment and returns its id.</summary>
    public async Task<Guid> AddDepositAsync(
        PaymentDepositStatus status = PaymentDepositStatus.Pending,
        string? receiptMetadataJson = null, Guid? id = null)
    {
        var now = DateTime.UtcNow;
        await using var db = new AppDbContext(Options);
        var period = await db.FinancialPeriods.FirstAsync();
        var depositId = id ?? Guid.NewGuid();
        db.PaymentDeposits.Add(new PaymentDepositEntity
        {
            PaymentDepositId = depositId, PeriodId = period.PeriodId, BuildingId = BuildingId,
            ApartmentId = ApartmentId, Amount = 125m, CurrencyCode = "EGP", Status = status,
            SubmittedAtUtc = now.AddHours(-1), Note = "Bank transfer", ReceiptMetadataJson = receiptMetadataJson,
            ConfirmedAtUtc = status == PaymentDepositStatus.Confirmed ? now : null,
            SourceSystem = "application"
        });
        await db.SaveChangesAsync();
        return depositId;
    }

    /// <summary>Widens or shifts the seeded financial period window to force workflow rejections.</summary>
    public async Task SetPeriodWindowAsync(DateTime startsAtUtc, DateTime endsAtUtc)
    {
        await using var db = new AppDbContext(Options);
        var period = await db.FinancialPeriods.FirstAsync();
        period.StartsAtUtc = startsAtUtc;
        period.EndsAtUtc = endsAtUtc;
        await db.SaveChangesAsync();
    }

    private static TenantMembershipEntity Membership(Guid tenantId, Guid accountId, DateTime now) => new()
    {
        MembershipId = Guid.NewGuid(), TenantId = tenantId, AccountId = accountId,
        Role = TenantMembershipRole.Viewer, Status = TenantMembershipStatus.Active,
        CreatedAtUtc = now, JoinedAtUtc = now
    };
}
