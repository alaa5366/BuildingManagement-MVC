using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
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

    /// <summary>The seeded building identifier.</summary>
    public const string BuildingId = "e2e00000000000000000000000000001";

    /// <summary>The fixed TOTP secret of the seeded platform SuperAdmin (test-only).</summary>
    public const string SuperAdminTotpSecret = "JBSWY3DPEHPK3PXPJBSWY3DPEHPK3PXP";

    // Must match IntegrationAppFactory's test-only Encryption:SecretKey.
    private const string TestEncryptionKey = "0123456789abcdef0123456789abcdef";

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
            factory, new Mock<IAuditLogger>().Object, new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);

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
            if (person == null)
                throw new InvalidOperationException("The seeded E2E resident person was not found.");
            var personId = person.PersonId;
            var account = person == null
                ? null
                : await db.UserAccounts.FirstOrDefaultAsync(x => x.PersonId == personId);
            if (account == null)
                throw new InvalidOperationException("The seeded E2E resident account was not found.");

            // Provisioned accounts must change their PIN on first sign-in; the tests
            // sign in with the seeded PIN, so the disposable E2E account is exempt.
            account.MustChangePin = false;
            account.AccountStatus = 1;

            // Self-healing: a previous test or restore may have left an old credential.
            var hasher = new BcryptPasswordHasher();
            var credentials = await db.UserCredentials.Where(x => x.AccountId == account.AccountId).ToListAsync();
            if (!credentials.Any(x => hasher.Verify(Pin, x.CredentialHash)))
            {
                foreach (var stale in credentials) stale.RevokedAtUtc ??= DateTime.UtcNow;
                db.UserCredentials.Add(new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(),
                    AccountId = account.AccountId,
                    CredentialType = 0,
                    CredentialHash = hasher.HashPin(Pin),
                    HashAlgorithm = "BCrypt.Net-Next",
                    CreatedAtUtc = DateTime.UtcNow
                });
            }

            // The apartment and its active occupancy must be usable for sign-in.
            var apartment = await db.Apartments.FirstAsync(x => x.BuildingId == buildingId && x.Id == aptId);
            apartment.IsClosed = false;
            apartment.IsDisabled = false;
            // Invoice/WhatsApp flows need a contact phone; older fixture rows may predate it.
            if (string.IsNullOrWhiteSpace(apartment.Phone)) apartment.Phone = Phone;
            var occupancy = await db.ApartmentOccupancies.FirstOrDefaultAsync(x =>
                x.PersonId == personId && x.BuildingId == buildingId && x.ApartmentId == aptId && x.ValidToUtc == null);
            if (occupancy == null)
            {
                db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(),
                    BuildingId = buildingId,
                    ApartmentId = aptId,
                    PersonId = personId,
                    OccupancyType = 1,
                    IsPrimary = true,
                    ValidFromUtc = DateTime.UtcNow.AddMinutes(-1),
                    RecordedAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                occupancy.IsPrimary = true;
                occupancy.ValidFromUtc = occupancy.ValidFromUtc > DateTime.UtcNow
                    ? DateTime.UtcNow.AddMinutes(-1)
                    : occupancy.ValidFromUtc;
            }

            if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == "resident"))
            {
                db.RoleDefinitions.Add(new RoleDefinitionEntity
                {
                    RoleKey = "resident",
                    DisplayName = "Resident",
                    IsSystemRole = true,
                    IsActive = true
                });
            }
            var residentAssignment = await db.UserRoleAssignments.FirstOrDefaultAsync(x =>
                x.AccountId == account.AccountId && x.RoleKey == "resident");
            if (residentAssignment == null)
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = account.AccountId,
                    RoleKey = "resident",
                    ScopeType = 2,
                    ScopeBuildingId = buildingId,
                    ScopeApartmentId = aptId,
                    ValidFromUtc = DateTime.UtcNow.AddMinutes(-1),
                    GrantedAtUtc = DateTime.UtcNow
                });
            }
            else
            {
                residentAssignment.RevokedAtUtc = null;
                if (residentAssignment.ValidFromUtc > DateTime.UtcNow)
                    residentAssignment.ValidFromUtc = DateTime.UtcNow.AddMinutes(-1);
            }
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
            // An open financial period so wallet/deposit flows can run.
            var nowUtc = DateTime.UtcNow;
            var periodKey = nowUtc.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
            if (!await db.FinancialPeriods.AnyAsync(x => x.BuildingId == buildingId && x.PeriodKey == periodKey))
            {
                var monthStart = new DateTime(nowUtc.Year, nowUtc.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                db.FinancialPeriods.Add(new FinancialPeriodEntity
                {
                    PeriodId = Guid.NewGuid(),
                    BuildingId = buildingId,
                    PeriodKey = periodKey,
                    TimeZoneId = "UTC",
                    Status = FinancialPeriodStatus.Open,
                    StartsAtUtc = monthStart,
                    EndsAtUtc = monthStart.AddMonths(1),
                    CreatedAtUtc = nowUtc
                });
            }

            if (!await db.Languages.AnyAsync(x => x.CultureCode == "ar"))
            {
                db.Languages.Add(new LanguageEntity
                {
                    CultureCode = "ar",
                    EnglishName = "Arabic",
                    NativeName = "العربية",
                    Direction = "rtl",
                    IsEnabled = true,
                    IsDefault = true,
                    SortOrder = 0,
                    UpdatedAtUtc = DateTime.UtcNow
                });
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
            permissionKeys.UnionWith(BuildingManagementMvc.Models.AdminPermissions.All);
            permissionKeys.UnionWith(BuildingManagementMvc.Models.AdminPermissions.SuperAdminAll);

            foreach (var roleKey in new[] { "admin", "superadmin" })
            {
                if (!await db.RoleDefinitions.AnyAsync(x => x.RoleKey == roleKey))
                {
                    db.RoleDefinitions.Add(new RoleDefinitionEntity
                    {
                        RoleKey = roleKey,
                        DisplayName = roleKey == "admin" ? "Building Administrator" : "Platform Super Administrator",
                        IsSystemRole = true,
                        IsActive = true
                    });
                }
                foreach (var permission in permissionKeys)
                {
                    if (!await db.RolePermissions.AnyAsync(x => x.RoleKey == roleKey && x.PermissionKey == permission))
                    {
                        db.RolePermissions.Add(new RolePermissionEntity
                        {
                            RoleKey = roleKey,
                            PermissionKey = permission,
                            Effect = (byte)AuthorizationEffect.Allow
                        });
                    }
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

            // A platform SuperAdmin (email sign-in) for the mobile platform endpoints.
            const string superAdminEmail = "superadmin@example.invalid";
            var superAdminPerson = await db.Persons.FirstOrDefaultAsync(x => x.PrimaryEmail == superAdminEmail);
            if (superAdminPerson == null)
            {
                superAdminPerson = new PersonEntity
                {
                    PersonId = Guid.NewGuid(),
                    DisplayName = "E2E SuperAdmin",
                    PrimaryEmail = superAdminEmail,
                    PrimaryPhone = "+201000000077",
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.Persons.Add(superAdminPerson);
                await db.SaveChangesAsync();
            }
            var superAdminAccount = await db.UserAccounts.FirstOrDefaultAsync(x => x.PersonId == superAdminPerson.PersonId);
            if (superAdminAccount == null)
            {
                superAdminAccount = new UserAccountEntity
                {
                    AccountId = Guid.NewGuid(),
                    PersonId = superAdminPerson.PersonId,
                    AccountStatus = 1,
                    MustChangePin = false,
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    NormalizedEmail = superAdminEmail.ToUpperInvariant(),
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.UserAccounts.Add(superAdminAccount);
                db.UserCredentials.Add(new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(),
                    AccountId = superAdminAccount.AccountId,
                    CredentialType = 0,
                    CredentialHash = new BcryptPasswordHasher().HashPin(Pin),
                    HashAlgorithm = "BCrypt.Net-Next",
                    CreatedAtUtc = DateTime.UtcNow
                });
                await db.SaveChangesAsync();
            }
            if (!await db.UserRoleAssignments.AnyAsync(x => x.AccountId == superAdminAccount.AccountId && x.RoleKey == "superadmin"))
            {
                db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = superAdminAccount.AccountId,
                    RoleKey = "superadmin",
                    ScopeType = 0,
                    ValidFromUtc = DateTime.UtcNow.AddDays(-1),
                    GrantedAtUtc = DateTime.UtcNow
                });
            }
            // Deterministic authenticator enrollment so MFA-required platform permissions
            // stay testable (a superadmin without MFA is denied by policy). The secret is a
            // fixed test value and the ciphertext uses the test-only encryption key.
            var mfaSetting = await db.UserTwoFactorSettings
                .FirstOrDefaultAsync(x => x.AccountId == superAdminAccount.AccountId);
            if (mfaSetting == null)
            {
                mfaSetting = new UserTwoFactorSettingEntity { AccountId = superAdminAccount.AccountId };
                db.UserTwoFactorSettings.Add(mfaSetting);
            }
            var encryption = new AesEncryptionService(new Microsoft.Extensions.Configuration.ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Encryption:SecretKey"] = TestEncryptionKey
                }).Build());
            mfaSetting.IsEnabled = true;
            mfaSetting.SecretCiphertext = System.Text.Encoding.UTF8.GetBytes(encryption.Encrypt(SuperAdminTotpSecret));
            mfaSetting.KeyVersion = "aes-gcm-v1";
            // Test-only: forget the last accepted step so tests running inside the same
            // 30-second TOTP window can reuse the computed code.
            mfaSetting.LastAcceptedTimeStep = null;
            mfaSetting.EnrolledAtUtc ??= DateTime.UtcNow;
            mfaSetting.UpdatedAtUtc = DateTime.UtcNow;
            await db.SaveChangesAsync();
        }

        // Verify from a fresh context: a silent no-op would surface later as a
        // misleading "invalid credentials" failure.
        await using (var verify = new AppDbContext(options))
        {
            if (!await verify.Persons.AnyAsync(x => x.PrimaryPhone == Phone) ||
                !await verify.UserAccounts.AnyAsync())
                throw new InvalidOperationException(
                    "The E2E seed did not persist. Check the seed connection string.");
        }
    }
}
