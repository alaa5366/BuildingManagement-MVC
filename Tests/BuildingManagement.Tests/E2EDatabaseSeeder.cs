using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Seeds a disposable database with the known E2E resident, an active tenant membership
/// and a wallet subscription. It is idempotent. Never point it at a real database: it
/// creates a known test resident (phone 01000000099, PIN 123456).
/// </summary>
public static class E2EDatabaseSeeder
{
    /// <summary>The seeded resident's normalized phone.</summary>
    public const string Phone = "+201000000099";

    /// <summary>The seeded resident's PIN.</summary>
    public const string Pin = "123456";

    private sealed class CtxFactory(DbContextOptions<AppDbContext> options) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    /// <summary>Creates the E2E building, resident, tenant membership and subscription when missing.</summary>
    public static async Task SeedAsync(string connectionString)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connectionString, o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .Options;
        var factory = new CtxFactory(options);

        const string buildingId = "e2e00000000000000000000000000001";
        const string floorId = "e2e00000000000000000000000000002";
        const string aptId = "e2e00000000000000000000000000003";

        await using (var db = new AppDbContext(options))
        {
            if (!await db.Buildings.AnyAsync(x => x.Id == buildingId))
            {
                db.Buildings.Add(new BuildingEntity
                {
                    Id = buildingId,
                    Name = "E2E Tower",
                    BuildingNumber = "BLD-900",
                    AdminWhatsapp = Phone
                });
                db.Floors.Add(new FloorEntity { BuildingId = buildingId, Id = floorId, Label = "Ground", SortOrder = 0 });
                db.Apartments.Add(new ApartmentEntity
                {
                    BuildingId = buildingId,
                    Id = aptId,
                    FloorId = floorId,
                    Number = 1,
                    Owner = "E2E Resident",
                    Phone = Phone
                });
                await db.SaveChangesAsync();
            }
        }

        var residents = new ResidentsService(
            factory, new Mock<IAuditLogger>().Object, new BcryptPasswordHasher(), NullLogger<ResidentsService>.Instance);

        var existing = await residents.GetByApartmentAsync(buildingId, aptId);
        if (existing.Count == 0)
        {
            await residents.CreateAsync(
                buildingId, aptId, "E2E Resident", Phone, Phone, email: null,
                isPrimary: true, isOwner: true, createdBy: "", initialPin: Pin);
        }

        // Sign-in requires the building to belong to an active tenant with an active membership.
        var tenantId = Guid.Parse("e2e00000-0000-0000-0000-000000000010");
        await using (var db = new AppDbContext(options))
        {
            // Target the seeded resident's own account: the database may contain
            // many other accounts, so never take an arbitrary first row.
            var person = await db.Persons.FirstOrDefaultAsync(x => x.PrimaryPhone == Phone);
            var account = person == null
                ? null
                : await db.UserAccounts.FirstOrDefaultAsync(x => x.PersonId == person.PersonId);
            if (account == null)
                throw new InvalidOperationException("The seeded E2E resident account was not found.");

            // Provisioned accounts must change their PIN on first sign-in; the tests
            // sign in with the seeded PIN, so the disposable E2E account is exempt.
            account.MustChangePin = false;
            if (!await db.Tenants.AnyAsync(x => x.TenantId == tenantId))
            {
                db.Tenants.Add(new TenantEntity
                {
                    TenantId = tenantId,
                    TenantKey = "e2e",
                    Name = "E2E Tenant",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow
                });
            }
            if (!await db.TenantMemberships.AnyAsync(x => x.TenantId == tenantId && x.AccountId == account.AccountId))
            {
                db.TenantMemberships.Add(new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = account.AccountId,
                    Role = TenantMembershipRole.Owner,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow,
                    JoinedAtUtc = DateTime.UtcNow
                });
            }
            var building = await db.Buildings.FirstAsync(x => x.Id == buildingId);
            building.TenantId = tenantId;

            // Active subscription whose plan enables every feature, so every screen
            // is reachable in the browser and integration tests.
            var planId = Guid.Parse("e2e00000-0000-0000-0000-000000000020");
            var now = DateTime.UtcNow;
            if (!await db.SubscriptionPlans.AnyAsync(x => x.PlanId == planId))
            {
                db.SubscriptionPlans.Add(new SubscriptionPlanEntity
                {
                    PlanId = planId,
                    Code = "e2e",
                    Name = "E2E Plan",
                    CreatedAtUtc = now
                });
            }
            foreach (var definition in PlanFeatureCatalog.All)
            {
                if (!await db.PlanFeatures.AnyAsync(x => x.PlanId == planId && x.FeatureKey == definition.Key))
                {
                    db.PlanFeatures.Add(new PlanFeatureEntity
                    {
                        PlanFeatureId = Guid.NewGuid(),
                        PlanId = planId,
                        FeatureKey = definition.Key,
                        IsEnabled = true
                    });
                }
            }
            if (!await db.Subscriptions.AnyAsync(x => x.TenantId == tenantId))
            {
                db.Subscriptions.Add(new SubscriptionEntity
                {
                    SubscriptionId = Guid.NewGuid(),
                    TenantId = tenantId,
                    PlanId = planId,
                    BillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = SubscriptionStatus.Active,
                    StartedAtUtc = now.AddDays(-1),
                    CurrentPeriodStartUtc = now.AddDays(-1),
                    CurrentPeriodEndUtc = now.AddDays(30),
                    CreatedAtUtc = now
                });
            }
            await db.SaveChangesAsync();
        }
    }
}
