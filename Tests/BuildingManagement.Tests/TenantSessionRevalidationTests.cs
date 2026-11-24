using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantSessionRevalidationTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private static SessionRevalidator CreateValidator(Factory factory) =>
        new(factory, new MemoryCache(new MemoryCacheOptions()), NullLogger<SessionRevalidator>.Instance);

    private static ClaimsPrincipal AdminPrincipal(Guid accountId, string stamp, Guid? tenantId) =>
        new(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new Claim(ClaimTypes.Role, "admin"),
            new Claim("targetIdentityAccount", "true"),
            new Claim("securityStamp", stamp),
            new Claim("buildingId", "building-tenant"),
            new Claim("twoFactorVerified", "true")
        }.Concat(tenantId.HasValue ? new[] { new Claim("tenant_id", tenantId.Value.ToString("D")) } : Array.Empty<Claim>()), "test"));

    private static async Task<(Guid AccountId, string Stamp)> SeedAdminAsync(
        AppDbContext db, Guid buildingTenantId, Guid? membershipTenantId, TenantMembershipStatus membershipStatus = TenantMembershipStatus.Active)
    {
        var now = DateTime.UtcNow;
        var tenantA = new TenantEntity
        {
            TenantId = buildingTenantId,
            TenantKey = "tenant-building",
            Name = "Building Tenant",
            Status = TenantStatus.Active,
            CreatedAtUtc = now
        };
        db.Tenants.Add(tenantA);

        if (membershipTenantId.HasValue && membershipTenantId.Value != buildingTenantId)
        {
            db.Tenants.Add(new TenantEntity
            {
                TenantId = membershipTenantId.Value,
                TenantKey = "tenant-membership",
                Name = "Membership Tenant",
                Status = TenantStatus.Active,
                CreatedAtUtc = now
            });
        }

        db.Buildings.Add(new BuildingEntity
        {
            Id = "building-tenant",
            BuildingNumber = "TENANT-1",
            Name = "Tenant Building",
            TenantId = buildingTenantId
        });
        db.Floors.Add(new FloorEntity { BuildingId = "building-tenant", Id = "floor-tenant", Label = "Floor" });
        db.Apartments.Add(new ApartmentEntity { BuildingId = "building-tenant", Id = "apartment-tenant", FloorId = "floor-tenant" });

        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Tenant Admin",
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
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "admin",
            DisplayName = "Administrator",
            IsActive = true
        });
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = "admin",
            PermissionKey = "residents.manage",
            Effect = 1
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "admin",
            ScopeType = 1,
            ScopeBuildingId = "building-tenant",
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
        {
            AccountId = accountId,
            IsEnabled = true,
            SecretCiphertext = new byte[] { 1, 2, 3 },
            KeyVersion = "aes-gcm-v1",
            EnrolledAtUtc = now.AddDays(-1)
        });

        if (membershipTenantId.HasValue)
        {
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = membershipTenantId.Value,
                AccountId = accountId,
                Role = TenantMembershipRole.Administrator,
                Status = membershipStatus,
                CreatedAtUtc = now,
                JoinedAtUtc = now
            });
        }

        await db.SaveChangesAsync();
        return (accountId, stamp);
    }

    [Fact]
    public async Task Tenant_admin_session_requires_active_membership_and_matching_building_owner()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, tenantId, tenantId);
        }

        var validator = CreateValidator(factory);
        Assert.True((await validator.ValidateAsync(AdminPrincipal(accountId, stamp, tenantId))).Valid);

        await using (var db = factory.CreateDbContext())
        {
            var membership = await db.TenantMemberships.SingleAsync(x => x.AccountId == accountId);
            membership.Status = TenantMembershipStatus.Suspended;
            await db.SaveChangesAsync();
        }

        Assert.False((await validator.ValidateAsync(AdminPrincipal(accountId, stamp, tenantId))).Valid);
    }

    [Fact]
    public async Task Tenant_claim_cannot_be_used_for_a_building_owned_by_another_tenant()
    {
        var factory = new Factory();
        var buildingTenantId = Guid.NewGuid();
        var membershipTenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, buildingTenantId, membershipTenantId);
        }

        var validator = CreateValidator(factory);
        Assert.False((await validator.ValidateAsync(AdminPrincipal(accountId, stamp, membershipTenantId))).Valid);
    }

    [Fact]
    public async Task Legacy_admin_cookie_is_rejected_after_its_building_is_assigned_to_a_tenant()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, tenantId, membershipTenantId: null);
        }

        var validator = CreateValidator(factory);
        Assert.False((await validator.ValidateAsync(AdminPrincipal(accountId, stamp, tenantId: null))).Valid);
    }

    [Fact]
    public async Task Impersonated_tenant_admin_revalidates_original_actor_membership_and_building_scope()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, tenantId, tenantId);
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "impersonated-resident"),
            new Claim(ClaimTypes.Role, "resident"),
            new Claim("impersonated", "true"),
            new Claim("impersonatedBy", accountId.ToString("D")),
            new Claim("impersonationActorUid", accountId.ToString("D")),
            new Claim("impersonationActorRole", "admin"),
            new Claim("impersonationActorPermissions", "[\"residents.manage\"]"),
            new Claim("impersonationActorSecurityStamp", stamp),
            new Claim("impersonationActorTwoFactorVerified", "true"),
            new Claim("impersonationActorTenantId", tenantId.ToString("D")),
            new Claim("impersonationTargetBuildingId", "building-tenant"),
            new Claim("impersonationTargetApartmentId", "apartment-tenant")
        }, "test"));

        var validator = CreateValidator(factory);
        Assert.True((await validator.ValidateAsync(principal)).Valid);

        var missingTenantContext = new ClaimsPrincipal(new ClaimsIdentity(
            principal.Claims.Where(claim => claim.Type != "impersonationActorTenantId"), "test"));
        Assert.False((await validator.ValidateAsync(missingTenantContext)).Valid);
    }
    [Fact]
    public async Task Customer_sign_in_is_rejected_for_unassigned_building()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "building-tenant",
                BuildingNumber = "UNASSIGNED-1",
                Name = "Unassigned Building",
                TenantId = null
            });
            await db.SaveChangesAsync();
        }

        var authentication = new IdentityAccountAuthenticationService(factory, null!);
        var authResult = new AuthResult
        {
            Success = true,
            UsesTargetIdentity = true,
            Role = "admin",
            Uid = Guid.NewGuid().ToString("D"),
            BuildingIds = new List<string> { "building-tenant" }
        };

        var resolved = await authentication.ResolveTenantSignInContextAsync(authResult);

        Assert.False(resolved.Valid);
        Assert.Null(resolved.TenantId);
    }

    [Fact]
    public async Task Sign_in_resolution_derives_tenant_from_building_and_requires_active_membership()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, tenantId, tenantId);
        }

        var authentication = new IdentityAccountAuthenticationService(factory, null!);
        var authResult = new AuthResult
        {
            Success = true,
            UsesTargetIdentity = true,
            Role = "admin",
            Uid = accountId.ToString("D"),
            BuildingIds = new List<string> { "building-tenant" }
        };

        var resolved = await authentication.ResolveTenantSignInContextAsync(authResult);
        Assert.True(resolved.Valid);
        Assert.Equal(tenantId, resolved.TenantId);

        await using (var db = factory.CreateDbContext())
        {
            var membership = await db.TenantMemberships.SingleAsync(x => x.AccountId == accountId);
            membership.Status = TenantMembershipStatus.Suspended;
            await db.SaveChangesAsync();
        }

        var rejected = await authentication.ResolveTenantSignInContextAsync(authResult);
        Assert.False(rejected.Valid);
        Assert.Null(rejected.TenantId);
    }

    [Fact]
    public async Task Active_tenant_membership_does_not_override_a_suspended_tenant()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        Guid accountId;
        string stamp;
        await using (var db = factory.CreateDbContext())
        {
            (accountId, stamp) = await SeedAdminAsync(db, tenantId, tenantId);
            var tenant = await db.Tenants.SingleAsync(x => x.TenantId == tenantId);
            tenant.Status = TenantStatus.Suspended;
            await db.SaveChangesAsync();
        }

        var validator = CreateValidator(factory);
        Assert.False((await validator.ValidateAsync(AdminPrincipal(accountId, stamp, tenantId))).Valid);
    }
    [Fact]
    public async Task Tenant_billing_session_is_valid_without_buildings_and_is_revoked_with_membership()
    {
        var factory = new Factory();
        var tenantId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var membershipId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;

        await using (var db = factory.CreateDbContext())
        {
            db.Tenants.Add(new TenantEntity
            {
                TenantId = tenantId,
                TenantKey = "tenant-billing-session",
                Name = "Tenant Billing Session",
                Status = TenantStatus.Active,
                CreatedAtUtc = now
            });
            db.Persons.Add(new PersonEntity
            {
                PersonId = personId,
                DisplayName = "Tenant Billing Owner",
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
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = membershipId,
                TenantId = tenantId,
                AccountId = accountId,
                Role = TenantMembershipRole.Owner,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now,
                JoinedAtUtc = now
            });
            db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
            {
                AccountId = accountId,
                IsEnabled = true,
                SecretCiphertext = new byte[] { 1, 2, 3 },
                KeyVersion = "aes-gcm-v1",
                EnrolledAtUtc = now.AddDays(-1)
            });
            await db.SaveChangesAsync();
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new Claim(ClaimTypes.Role, "tenantbilling"),
            new Claim("targetIdentityAccount", "true"),
            new Claim("securityStamp", stamp),
            new Claim("tenant_id", tenantId.ToString("D")),
            new Claim("tenant_role", "Owner"),
            new Claim("twoFactorVerified", "true")
        }, "test"));

        var validator = CreateValidator(factory);
        Assert.True((await validator.ValidateAsync(principal)).Valid);

        await using (var db = factory.CreateDbContext())
        {
            var membership = await db.TenantMemberships.SingleAsync(item => item.MembershipId == membershipId);
            membership.Status = TenantMembershipStatus.Revoked;
            await db.SaveChangesAsync();
        }

        Assert.False((await validator.ValidateAsync(principal)).Valid);
    }
}
