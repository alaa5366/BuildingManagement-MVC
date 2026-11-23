using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantMembershipManagementServiceTests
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

    private sealed record Seed(Guid TenantId, Guid ActorId, Guid OwnerId, Guid MemberId, Guid OwnerMembershipId);

    private static async Task<Seed> SeedAsync(Factory factory, bool includePlatformRole = true)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var actorPersonId = Guid.NewGuid();
        var ownerPersonId = Guid.NewGuid();
        var memberPersonId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var memberId = Guid.NewGuid();
        var ownerMembershipId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.Persons.AddRange(
            new PersonEntity { PersonId = actorPersonId, DisplayName = "Platform Actor", CreatedAtUtc = now },
            new PersonEntity { PersonId = ownerPersonId, DisplayName = "Tenant Owner", PrimaryPhone = "+201000000701", CreatedAtUtc = now },
            new PersonEntity { PersonId = memberPersonId, DisplayName = "Tenant Member", PrimaryPhone = "+201000000702", CreatedAtUtc = now });
        db.UserAccounts.AddRange(
            new UserAccountEntity { AccountId = actorId, PersonId = actorPersonId, AccountStatus = 1, SecurityStamp = "platform", CreatedAtUtc = now },
            new UserAccountEntity { AccountId = ownerId, PersonId = ownerPersonId, AccountStatus = 1, SecurityStamp = "owner", CreatedAtUtc = now },
            new UserAccountEntity { AccountId = memberId, PersonId = memberPersonId, AccountStatus = 1, SecurityStamp = "member", CreatedAtUtc = now });
        db.UserCredentials.AddRange(
            new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = ownerId, CredentialType = 0,
                CredentialHash = "test-owner-pin", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = now
            },
            new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = memberId, CredentialType = 0,
                CredentialHash = "test-member-pin", HashAlgorithm = "bcrypt-v1", CreatedAtUtc = now
            });
        if (includePlatformRole)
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
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "MEMBERSHIP-TEST",
            Name = "Membership Test",
            Status = TenantStatus.Active,
            CreatedAtUtc = now
        });
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = ownerMembershipId,
            TenantId = tenantId,
            AccountId = ownerId,
            Role = TenantMembershipRole.Owner,
            Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now,
            JoinedAtUtc = now
        });
        await db.SaveChangesAsync();
        return new Seed(tenantId, actorId, ownerId, memberId, ownerMembershipId);
    }

    private static TenantMembershipManagementService CreateService(Factory factory) =>
        new(factory, NullLogger<TenantMembershipManagementService>.Instance);

    [Fact]
    public async Task Add_update_suspend_and_reactivate_membership_are_audited_without_touching_building_roles()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var service = CreateService(factory);

        var added = await service.AddOrReactivateAsync(
            seed.ActorId, seed.TenantId, seed.MemberId, TenantMembershipRole.Viewer);
        Assert.True(added.Success);

        var changed = await service.UpdateRoleAsync(
            seed.ActorId, added.MembershipId!.Value, TenantMembershipRole.BillingManager);
        Assert.True(changed.Success);

        var suspended = await service.SetStatusAsync(
            seed.ActorId, added.MembershipId.Value, TenantMembershipStatus.Suspended);
        Assert.True(suspended.Success);

        var reactivated = await service.AddOrReactivateAsync(
            seed.ActorId, seed.TenantId, seed.MemberId, TenantMembershipRole.Administrator);
        Assert.True(reactivated.Success);
        Assert.Equal(added.MembershipId, reactivated.MembershipId);

        await using var db = factory.CreateDbContext();
        var membership = await db.TenantMemberships.SingleAsync(item => item.MembershipId == added.MembershipId);
        Assert.Equal(TenantMembershipRole.Administrator, membership.Role);
        Assert.Equal(TenantMembershipStatus.Active, membership.Status);
        Assert.Null(membership.RevokedAtUtc);
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.MembershipAdded");
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.MembershipRoleChanged");
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.MembershipSuspended");
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Tenant.MembershipReactivated");
        var originalAssignments = await db.UserRoleAssignments.ToListAsync();
        Assert.Single(originalAssignments);
        Assert.Equal("superadmin", originalAssignments[0].RoleKey);
    }

    [Fact]
    public async Task Last_active_owner_cannot_be_demoted_suspended_or_revoked()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var service = CreateService(factory);

        var demoted = await service.UpdateRoleAsync(
            seed.ActorId, seed.OwnerMembershipId, TenantMembershipRole.Administrator);
        Assert.False(demoted.Success);
        Assert.Equal("LastActiveOwnerRequired", demoted.Error);

        var suspended = await service.SetStatusAsync(
            seed.ActorId, seed.OwnerMembershipId, TenantMembershipStatus.Suspended);
        Assert.False(suspended.Success);
        Assert.Equal("LastActiveOwnerRequired", suspended.Error);

        var revoked = await service.SetStatusAsync(
            seed.ActorId, seed.OwnerMembershipId, TenantMembershipStatus.Revoked);
        Assert.False(revoked.Success);
        Assert.Equal("LastActiveOwnerRequired", revoked.Error);

        await using var db = factory.CreateDbContext();
        var owner = await db.TenantMemberships.SingleAsync(item => item.MembershipId == seed.OwnerMembershipId);
        Assert.Equal(TenantMembershipRole.Owner, owner.Role);
        Assert.Equal(TenantMembershipStatus.Active, owner.Status);
    }

    [Fact]
    public async Task Non_platform_actor_cannot_add_or_change_tenant_memberships()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, includePlatformRole: false);
        var service = CreateService(factory);

        var added = await service.AddOrReactivateAsync(
            seed.ActorId, seed.TenantId, seed.MemberId, TenantMembershipRole.Administrator);
        Assert.False(added.Success);
        Assert.Equal("PlatformSuperAdminRequired", added.Error);

        var changed = await service.UpdateRoleAsync(
            seed.ActorId, seed.OwnerMembershipId, TenantMembershipRole.Administrator);
        Assert.False(changed.Success);
        Assert.Equal("PlatformSuperAdminRequired", changed.Error);
    }
    [Fact]
    public async Task Active_plan_user_limit_blocks_new_tenant_members_without_creating_membership_or_audit()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var planId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using (var db = factory.CreateDbContext())
        {
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity
            {
                PlanId = planId, Code = "ONE-USER", Name = "One user",
                CurrencyCode = "EGP", MonthlyPrice = 100m, AnnualPrice = 1000m,
                MaxUsers = 1, IsActive = true, CreatedAtUtc = now
            });
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = Guid.NewGuid(), TenantId = seed.TenantId, PlanId = planId,
                BillingCycle = SubscriptionBillingCycle.Trial, Status = SubscriptionStatus.Trial,
                PriceAmount = 0m, CurrencyCode = "EGP", StartedAtUtc = now,
                CurrentPeriodStartUtc = now, CurrentPeriodEndUtc = now.AddDays(14), CreatedAtUtc = now
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(factory);
        var result = await service.AddOrReactivateAsync(
            seed.ActorId, seed.TenantId, seed.MemberId, TenantMembershipRole.Viewer);

        Assert.False(result.Success);
        Assert.Equal("PlanUserLimitExceeded", result.Error);
        await using var verify = factory.CreateDbContext();
        Assert.DoesNotContain(await verify.TenantMemberships.ToListAsync(),
            item => item.TenantId == seed.TenantId && item.AccountId == seed.MemberId);
        Assert.DoesNotContain(await verify.TenantAuditEvents.ToListAsync(),
            item => item.TenantId == seed.TenantId && item.EventType == "Tenant.MembershipAdded");
    }
}
