using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantProvisioningServiceTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private static async Task<(Guid ActorId, Guid OwnerId, Guid PlanId)> SeedAsync(
        Factory factory, bool actorIsSuperAdmin = true, bool secondBuilding = true)
    {
        await using var db = factory.CreateDbContext();
        var now = DateTime.UtcNow;
        var actorPersonId = Guid.NewGuid();
        var ownerPersonId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var planId = Guid.NewGuid();

        db.Persons.AddRange(
            new PersonEntity
            {
                PersonId = actorPersonId,
                DisplayName = "Platform Operator",
                CreatedAtUtc = now
            },
            new PersonEntity
            {
                PersonId = ownerPersonId,
                DisplayName = "Tenant Owner",
                PrimaryPhone = "+201000000099",
                CreatedAtUtc = now
            });
        db.UserAccounts.AddRange(
            new UserAccountEntity
            {
                AccountId = actorId,
                PersonId = actorPersonId,
                AccountStatus = 1,
                SecurityStamp = "platform-stamp",
                CreatedAtUtc = now
            },
            new UserAccountEntity
            {
                AccountId = ownerId,
                PersonId = ownerPersonId,
                AccountStatus = 1,
                SecurityStamp = "owner-stamp",
                CreatedAtUtc = now
            });
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(),
            AccountId = ownerId,
            CredentialType = 0,
            CredentialHash = "synthetic-test-pin-hash",
            HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = now
        });

        if (actorIsSuperAdmin)
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "superadmin",
                DisplayName = "Platform SuperAdmin",
                IsSystemRole = true,
                IsActive = true
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(),
                AccountId = actorId,
                RoleKey = "superadmin",
                ScopeType = 0,
                ValidFromUtc = now.AddDays(-1),
                GrantedAtUtc = now.AddDays(-1)
            });
        }

        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId,
            Code = "STARTER",
            Name = "Starter",
            CurrencyCode = "EGP",
            MonthlyPrice = 100m,
            AnnualPrice = 1000m,
            MaxBuildings = 3,
            MaxUsers = 20,
            IsActive = true,
            CreatedAtUtc = now
        });

        db.Buildings.Add(new BuildingEntity
        {
            Id = "building-a",
            BuildingNumber = "A-1",
            Name = "Building A"
        });
        if (secondBuilding)
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "building-b",
                BuildingNumber = "B-1",
                Name = "Building B"
            });
        }

        await db.SaveChangesAsync();
        return (actorId, ownerId, planId);
    }

    [Fact]
    public async Task Provisioning_creates_separate_tenant_memberships_for_existing_building_admins_and_residents()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var now = DateTime.UtcNow;
        var adminPersonId = Guid.NewGuid();
        var residentPersonId = Guid.NewGuid();
        var adminAccountId = Guid.NewGuid();
        var residentAccountId = Guid.NewGuid();

        await using (var db = factory.CreateDbContext())
        {
            db.Persons.AddRange(
                new PersonEntity { PersonId = adminPersonId, DisplayName = "Existing Building Admin", CreatedAtUtc = now },
                new PersonEntity { PersonId = residentPersonId, DisplayName = "Existing Resident", CreatedAtUtc = now });
            db.UserAccounts.AddRange(
                new UserAccountEntity { AccountId = adminAccountId, PersonId = adminPersonId, AccountStatus = 1, SecurityStamp = "admin-stamp", CreatedAtUtc = now },
                new UserAccountEntity { AccountId = residentAccountId, PersonId = residentPersonId, AccountStatus = 1, SecurityStamp = "resident-stamp", CreatedAtUtc = now });
            db.RoleDefinitions.AddRange(
                new RoleDefinitionEntity { RoleKey = "admin", DisplayName = "Building Admin", IsActive = true },
                new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsActive = true });
            db.UserRoleAssignments.AddRange(
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = adminAccountId, RoleKey = "admin",
                    ScopeType = 1, ScopeBuildingId = "building-a",
                    ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
                },
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = residentAccountId, RoleKey = "resident",
                    ScopeType = 2, ScopeBuildingId = "building-a", ScopeApartmentId = "apt-a",
                    ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
                });
            db.Floors.Add(new FloorEntity { BuildingId = "building-a", Id = "floor-a", Label = "Ground" });
            db.Apartments.Add(new ApartmentEntity { BuildingId = "building-a", Id = "apt-a", FloorId = "floor-a" });
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(),
                BuildingId = "building-a",
                ApartmentId = "apt-a",
                PersonId = residentPersonId,
                OccupancyType = 1,
                IsPrimary = true,
                ValidFromUtc = now.AddDays(-10),
                RecordedAtUtc = now.AddDays(-10)
            });
            await db.SaveChangesAsync();
        }

        var result = await CreateService(factory).ProvisionAsync(seed.ActorId, new TenantProvisioningRequest
        {
            TenantKey = "MAPPED-BUILDING",
            Name = "Mapped Building Tenant",
            OwnerAccountId = seed.OwnerId,
            PlanId = seed.PlanId,
            BuildingIds = new List<string> { "building-a" }
        });

        Assert.True(result.Success);
        await using var verify = factory.CreateDbContext();
        var memberships = await verify.TenantMemberships.Where(item => item.TenantId == result.TenantId).ToListAsync();
        Assert.Equal(3, memberships.Count);
        Assert.Equal(TenantMembershipRole.Owner, memberships.Single(item => item.AccountId == seed.OwnerId).Role);
        Assert.Equal(TenantMembershipRole.Administrator, memberships.Single(item => item.AccountId == adminAccountId).Role);
        Assert.Equal(TenantMembershipRole.Viewer, memberships.Single(item => item.AccountId == residentAccountId).Role);

        var assignments = await verify.UserRoleAssignments.Where(item =>
            item.AccountId == adminAccountId || item.AccountId == residentAccountId).ToListAsync();
        Assert.Equal(2, assignments.Count);
        Assert.Contains(assignments, item => item.AccountId == adminAccountId && item.RoleKey == "admin" && item.ScopeBuildingId == "building-a");
        Assert.Contains(assignments, item => item.AccountId == residentAccountId && item.RoleKey == "resident" && item.ScopeApartmentId == "apt-a");
        Assert.Contains(await verify.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.BuildingAdministratorMembershipCreated");
        Assert.Contains(await verify.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.ResidentViewerMembershipCreated");
    }
    private static TenantProvisioningService CreateService(Factory factory) =>
        new(factory, NullLogger<TenantProvisioningService>.Instance);

    [Fact]
    public async Task Provisioning_creates_tenant_owner_trial_license_audit_and_explicit_building_assignments_atomically()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var service = CreateService(factory);

        var result = await service.ProvisionAsync(seed.ActorId, new TenantProvisioningRequest
        {
            TenantKey = "acme-property",
            Name = "Acme Property Management",
            OwnerAccountId = seed.OwnerId,
            PlanId = seed.PlanId,
            BuildingIds = new List<string> { "building-a", "building-b" },
            CorrelationId = "provision-test-001"
        });

        Assert.True(result.Success);
        Assert.NotNull(result.TenantId);
        Assert.NotNull(result.SubscriptionId);
        Assert.NotNull(result.LicenseId);

        await using var db = factory.CreateDbContext();
        var tenant = await db.Tenants.SingleAsync(item => item.TenantId == result.TenantId);
        Assert.Equal("ACME-PROPERTY", tenant.TenantKey);
        Assert.Equal(TenantStatus.Active, tenant.Status);

        var membership = await db.TenantMemberships.SingleAsync(item => item.TenantId == result.TenantId);
        Assert.Equal(seed.OwnerId, membership.AccountId);
        Assert.Equal(TenantMembershipRole.Owner, membership.Role);
        Assert.Equal(TenantMembershipStatus.Active, membership.Status);

        var subscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == result.SubscriptionId);
        Assert.Equal(SubscriptionStatus.Trial, subscription.Status);
        Assert.Equal(SubscriptionBillingCycle.Trial, subscription.BillingCycle);
        Assert.Equal(0m, subscription.PriceAmount);
        Assert.NotNull(subscription.TrialStartedAtUtc);
        Assert.NotNull(subscription.TrialEndsAtUtc);
        Assert.Equal(14, (subscription.TrialEndsAtUtc!.Value - subscription.TrialStartedAtUtc!.Value).Days);

        var license = await db.Licenses.SingleAsync(item => item.LicenseId == result.LicenseId);
        Assert.Equal(LicenseStatus.Active, license.Status);
        Assert.Equal(subscription.SubscriptionId, license.SubscriptionId);
        Assert.Equal(result.TenantId, license.TenantId);
        Assert.Equal(subscription.TrialEndsAtUtc, license.ValidUntilUtc);
        Assert.Equal(48, license.LicenseCode.Length);

        var buildings = await db.Buildings.Where(item => item.Id == "building-a" || item.Id == "building-b").ToListAsync();
        Assert.Equal(2, buildings.Count);
        Assert.All(buildings, building => Assert.Equal(result.TenantId, building.TenantId));

        var auditEvents = await db.TenantAuditEvents.Where(item => item.TenantId == result.TenantId).ToListAsync();
        Assert.Equal(6, auditEvents.Count);
        Assert.Contains(auditEvents, item => item.EventType == "Tenant.Provisioned");
        Assert.Contains(auditEvents, item => item.EventType == "Tenant.OwnerMembershipCreated");
        Assert.Contains(auditEvents, item => item.EventType == "Subscription.TrialStarted");
        Assert.Contains(auditEvents, item => item.EventType == "License.Issued");
        Assert.Equal(2, auditEvents.Count(item => item.EventType == "Building.AssignedToTenant"));
    }

    [Fact]
    public async Task Provisioning_rejects_non_platform_actor_without_creating_any_tenant_data()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, actorIsSuperAdmin: false);
        var result = await CreateService(factory).ProvisionAsync(seed.ActorId, new TenantProvisioningRequest
        {
            TenantKey = "NOT-AUTHORIZED",
            Name = "Unauthorized",
            OwnerAccountId = seed.OwnerId,
            PlanId = seed.PlanId
        });

        Assert.False(result.Success);
        Assert.Equal("PlatformSuperAdminRequired", result.Error);
        await using var db = factory.CreateDbContext();
        Assert.Empty(await db.Tenants.ToListAsync());
        Assert.Empty(await db.TenantMemberships.ToListAsync());
        Assert.Empty(await db.Subscriptions.ToListAsync());
    }

    [Fact]
    public async Task Provisioning_rejects_a_building_already_owned_by_another_tenant_without_partial_records()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, secondBuilding: false);
        await using (var db = factory.CreateDbContext())
        {
            var existingTenantId = Guid.NewGuid();
            db.Tenants.Add(new TenantEntity
            {
                TenantId = existingTenantId,
                TenantKey = "EXISTING-TENANT",
                Name = "Existing Tenant",
                Status = TenantStatus.Active,
                CreatedAtUtc = DateTime.UtcNow
            });
            var building = await db.Buildings.SingleAsync(item => item.Id == "building-a");
            building.TenantId = existingTenantId;
            await db.SaveChangesAsync();
        }

        var result = await CreateService(factory).ProvisionAsync(seed.ActorId, new TenantProvisioningRequest
        {
            TenantKey = "NEW-TENANT",
            Name = "New Tenant",
            OwnerAccountId = seed.OwnerId,
            PlanId = seed.PlanId,
            BuildingIds = new List<string> { "building-a" }
        });

        Assert.False(result.Success);
        Assert.Equal("BuildingAlreadyAssigned", result.Error);
        await using var verify = factory.CreateDbContext();
        Assert.Single(await verify.Tenants.ToListAsync());
        Assert.Empty(await verify.TenantMemberships.ToListAsync());
        Assert.Empty(await verify.Subscriptions.ToListAsync());
    }

    [Fact]
    public async Task Provisioning_rejects_plan_building_limit_before_creating_tenant()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            var plan = await db.SubscriptionPlans.SingleAsync(item => item.PlanId == seed.PlanId);
            plan.MaxBuildings = 1;
            await db.SaveChangesAsync();
        }

        var result = await CreateService(factory).ProvisionAsync(seed.ActorId, new TenantProvisioningRequest
        {
            TenantKey = "LIMITED-TENANT",
            Name = "Limited Tenant",
            OwnerAccountId = seed.OwnerId,
            PlanId = seed.PlanId,
            BuildingIds = new List<string> { "building-a", "building-b" }
        });

        Assert.False(result.Success);
        Assert.Equal("PlanBuildingLimitExceeded", result.Error);
        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.Tenants.ToListAsync());
        Assert.All(await verify.Buildings.ToListAsync(), building => Assert.Null(building.TenantId));
    }
}
