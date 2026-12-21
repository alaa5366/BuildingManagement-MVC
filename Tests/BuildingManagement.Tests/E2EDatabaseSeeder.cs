using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using System.Reflection;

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

    private static readonly SemaphoreSlim Gate = new(1, 1);

    /// <summary>Creates the E2E building, resident, admin, tenant membership and subscription when missing.</summary>
    public static async Task SeedAsync(string connectionString)
    {
        // Several test classes seed the same database; serialize them inside this process.
        await Gate.WaitAsync();
        try
        {
            await SeedCoreAsync(connectionString);
        }
        finally
        {
            Gate.Release();
        }
    }

    private static async Task SeedCoreAsync(string connectionString)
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

        // A building administrator with every admin permission, used by the admin web tests.
        const string adminPhone = "+201000000088";
        await using (var db = new AppDbContext(options))
        {
            var adminPerson = await db.Persons.FirstOrDefaultAsync(x => x.PrimaryPhone == adminPhone);
            if (adminPerson == null)
            {
                adminPerson = new PersonEntity
                {
                    PersonId = Guid.NewGuid(),
                    DisplayName = "E2E Admin",
                    PrimaryPhone = adminPhone,
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.Persons.Add(adminPerson);
                await db.SaveChangesAsync();
            }

            var adminAccount = await db.UserAccounts.FirstOrDefaultAsync(x => x.PersonId == adminPerson.PersonId);
            if (adminAccount == null)
            {
                adminAccount = new UserAccountEntity
                {
                    AccountId = Guid.NewGuid(),
                    PersonId = adminPerson.PersonId,
                    AccountStatus = 1,
                    MustChangePin = false,
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.UserAccounts.Add(adminAccount);
                db.UserCredentials.Add(new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(),
                    AccountId = adminAccount.AccountId,
                    CredentialType = 0,
                    CredentialHash = new BcryptPasswordHasher().HashPin(Pin),
                    HashAlgorithm = "BCrypt.Net-Next",
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }

            if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == "admin"))
            {
                db.RoleDefinitions.Add(new RoleDefinitionEntity
                {
                    RoleKey = "admin",
                    DisplayName = "Building Administrator",
                    IsSystemRole = true,
                    IsActive = true
                });
            }
            if (!await db.UserRoleAssignments.AnyAsync(x => x.AccountId == adminAccount.AccountId && x.RoleKey == "admin"))
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = adminAccount.AccountId,
                    RoleKey = "admin",
                    ScopeType = 1,
                    ScopeBuildingId = buildingId,
                    ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                    GrantedAtUtc = DateTime.UtcNow
                });
            }
            // Grant every permission the web assembly actually uses (attributes may use
            // string literals that are not part of the AdminPermissions constants).
            var permissionKeys = new HashSet<string>(StringComparer.Ordinal);
            var webAssembly = typeof(BuildingManagementMvc.Controllers.WalletController).Assembly;
            foreach (var type in webAssembly.GetTypes())
            {
                foreach (var attribute in type.GetCustomAttributes<BuildingManagementMvc.Attributes.AdminPermissionAttribute>(inherit: true))
                    permissionKeys.Add(attribute.Permission);
                foreach (var method in type.GetMethods(
                    System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static))
                {
                    foreach (var attribute in method.GetCustomAttributes<BuildingManagementMvc.Attributes.AdminPermissionAttribute>(inherit: true))
                        permissionKeys.Add(attribute.Permission);
                }
            }
            permissionKeys.UnionWith(typeof(BuildingManagementMvc.Models.AdminPermissions)
                .GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
                .Where(field => field.IsLiteral)
                .Select(field => (string)field.GetValue(null)!));

            foreach (var permission in permissionKeys)
            {
                if (!await db.RolePermissions.AnyAsync(x => x.RoleKey == "admin" && x.PermissionKey == permission))
                {
                    db.RolePermissions.Add(new RolePermissionEntity
                    {
                        RoleKey = "admin",
                        PermissionKey = permission,
                        Effect = (byte)AuthorizationEffect.Allow
                    });
                }
            }
            if (!await db.TenantMemberships.AnyAsync(x => x.TenantId == tenantId && x.AccountId == adminAccount.AccountId))
            {
                db.TenantMemberships.Add(new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = adminAccount.AccountId,
                    Role = TenantMembershipRole.Administrator,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow,
                    JoinedAtUtc = DateTime.UtcNow
                });
            }
            await db.SaveChangesAsync();
        }
    }
}
