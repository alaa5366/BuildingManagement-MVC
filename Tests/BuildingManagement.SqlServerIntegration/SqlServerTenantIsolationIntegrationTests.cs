using System.Security.Claims;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.SqlServerIntegration;

/// <summary>SQL Server-only tenant ownership and cross-context concurrency checks.</summary>
[Trait("Category", "SqlServerIntegration")]
public sealed class SqlServerTenantIsolationIntegrationTests
{
    private sealed class SqlServerContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public SqlServerContextFactory(string connectionString)
        {
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString, options => options.CommandTimeout(60))
                .Options;
        }

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    private static SqlServerContextFactory CreateFactory()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set BM_SQLSERVER_TEST_CONNECTION to an approved local QA database.");
        return new SqlServerContextFactory(connectionString);
    }

    private static AuthorizationFilterContext CreateFilterContext(ClaimsPrincipal user)
    {
        var http = new DefaultHttpContext { User = user };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
        return new AuthorizationFilterContext(action, new List<IFilterMetadata>());
    }

    [SqlServerFact]
    public async Task SqlServer_rowversion_rejects_a_stale_update_from_a_second_context()
    {
        var factory = CreateFactory();
        var buildingId = $"qa-rowversion-{Guid.NewGuid():N}";
        try
        {
            await using (var seed = await factory.CreateDbContextAsync())
            {
                seed.Buildings.Add(new BuildingEntity
                {
                    Id = buildingId,
                    BuildingNumber = $"QA-RV-{Guid.NewGuid():N}",
                    Name = "SQL Server rowversion fixture",
                    DataVersion = "1"
                });
                await seed.SaveChangesAsync();
            }

            await using var first = await factory.CreateDbContextAsync();
            await using var second = await factory.CreateDbContextAsync();
            var firstCopy = await first.Buildings.SingleAsync(item => item.Id == buildingId);
            var staleCopy = await second.Buildings.SingleAsync(item => item.Id == buildingId);

            firstCopy.Name = "First context committed";
            await first.SaveChangesAsync();

            staleCopy.Name = "Stale second context must fail";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

            await using var verify = await factory.CreateDbContextAsync();
            Assert.Equal("First context committed",
                await verify.Buildings.Where(item => item.Id == buildingId).Select(item => item.Name).SingleAsync());
        }
        finally
        {
            await using var cleanup = await factory.CreateDbContextAsync();
            var fixture = await cleanup.Buildings.SingleOrDefaultAsync(item => item.Id == buildingId);
            if (fixture is not null)
            {
                cleanup.Buildings.Remove(fixture);
                await cleanup.SaveChangesAsync();
            }
        }
    }

    [SqlServerFact]
    public async Task SqlServer_feature_filter_rejects_a_tenant_claim_for_another_tenants_building()
    {
        var factory = CreateFactory();
        var buildingId = $"qa-tenant-scope-{Guid.NewGuid():N}";
        var owningTenantId = Guid.NewGuid();
        var claimedTenantId = Guid.NewGuid();
        try
        {
            await using (var seed = await factory.CreateDbContextAsync())
            {
                seed.Tenants.Add(new TenantEntity
                {
                    TenantId = owningTenantId,
                    TenantKey = "QA-" + Guid.NewGuid().ToString("N")[..12],
                    Name = "SQL tenant ownership fixture",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow
                });
                seed.Buildings.Add(new BuildingEntity
                {
                    Id = buildingId,
                    BuildingNumber = $"QA-TN-{Guid.NewGuid():N}",
                    Name = "Tenant ownership fixture",
                    DataVersion = "1",
                    TenantId = owningTenantId
                });
                await seed.SaveChangesAsync();
            }

            var filter = new PlanFeatureAuthorizationFilter(
                "maintenance", new TenantFeatureEntitlementService(factory), factory);
            var context = CreateFilterContext(new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("buildingId", buildingId),
                new Claim("tenant_id", claimedTenantId.ToString("D")),
                new Claim(ClaimTypes.Role, "admin")
            }, "sql-server-integration")));

            await filter.OnAuthorizationAsync(context);

            Assert.IsType<ForbidResult>(context.Result);
        }
        finally
        {
            await using var cleanup = await factory.CreateDbContextAsync();
            var building = await cleanup.Buildings.SingleOrDefaultAsync(item => item.Id == buildingId);
            if (building is not null) cleanup.Buildings.Remove(building);
            var tenant = await cleanup.Tenants.SingleOrDefaultAsync(item => item.TenantId == owningTenantId);
            if (tenant is not null) cleanup.Tenants.Remove(tenant);
            await cleanup.SaveChangesAsync();
        }
    }
    [SqlServerFact]
    public async Task SqlServer_independent_contexts_allow_only_one_pending_payment_per_subscription()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set BM_SQLSERVER_TEST_CONNECTION to an approved local QA database.");

        // Separate factories model independent application scopes/instances.
        var firstFactory = new SqlServerContextFactory(connectionString);
        var secondFactory = new SqlServerContextFactory(connectionString);
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var now = DateTime.UtcNow;

        try
        {
            await using (var seed = await firstFactory.CreateDbContextAsync())
            {
                seed.Tenants.Add(new TenantEntity
                {
                    TenantId = tenantId,
                    TenantKey = "QA-PAY-" + Guid.NewGuid().ToString("N")[..12],
                    Name = "Concurrent payment fixture",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = now
                });
                seed.SubscriptionPlans.Add(new SubscriptionPlanEntity
                {
                    PlanId = planId,
                    Code = "QA-" + Guid.NewGuid().ToString("N")[..12],
                    Name = "Concurrent payment test",
                    CurrencyCode = "EGP",
                    MonthlyPrice = 100,
                    AnnualPrice = 1000,
                    IsActive = true,
                    CreatedAtUtc = now
                });
                seed.Subscriptions.Add(new SubscriptionEntity
                {
                    SubscriptionId = subscriptionId,
                    TenantId = tenantId,
                    PlanId = planId,
                    BillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = SubscriptionStatus.Active,
                    PriceAmount = 100,
                    CurrencyCode = "EGP",
                    StartedAtUtc = now,
                    CurrentPeriodStartUtc = now,
                    CurrentPeriodEndUtc = now.AddMonths(1),
                    CreatedAtUtc = now
                });
                await seed.SaveChangesAsync();
            }

            async Task<bool> TryInsertPendingPaymentAsync(
                IDbContextFactory<AppDbContext> factory, Guid paymentId)
            {
                await using var db = await factory.CreateDbContextAsync();
                db.ManualPayments.Add(new ManualPaymentEntity
                {
                    PaymentId = paymentId,
                    TenantId = tenantId,
                    SubscriptionId = subscriptionId,
                    Amount = 100,
                    CurrencyCode = "EGP",
                    Method = ManualPaymentMethod.BankTransfer,
                    RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = ManualPaymentStatus.PendingReview,
                    SubmittedAtUtc = DateTime.UtcNow,
                    CreatedAtUtc = DateTime.UtcNow
                });
                try
                {
                    await db.SaveChangesAsync();
                    return true;
                }
                catch (DbUpdateException)
                {
                    return false;
                }
            }

            var outcomes = await Task.WhenAll(
                TryInsertPendingPaymentAsync(firstFactory, Guid.NewGuid()),
                TryInsertPendingPaymentAsync(secondFactory, Guid.NewGuid()));

            Assert.Single(outcomes.Where(success => success));
            Assert.Single(outcomes.Where(success => !success));

            await using var verify = await firstFactory.CreateDbContextAsync();
            Assert.Equal(1, await verify.ManualPayments.CountAsync(item =>
                item.SubscriptionId == subscriptionId && item.Status == ManualPaymentStatus.PendingReview));
        }
        finally
        {
            await using var cleanup = await firstFactory.CreateDbContextAsync();
            var payments = await cleanup.ManualPayments
                .Where(item => item.SubscriptionId == subscriptionId).ToListAsync();
            cleanup.ManualPayments.RemoveRange(payments);
            var subscription = await cleanup.Subscriptions
                .SingleOrDefaultAsync(item => item.SubscriptionId == subscriptionId);
            if (subscription is not null) cleanup.Subscriptions.Remove(subscription);
            var plan = await cleanup.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == planId);
            if (plan is not null) cleanup.SubscriptionPlans.Remove(plan);
            var tenant = await cleanup.Tenants.SingleOrDefaultAsync(item => item.TenantId == tenantId);
            if (tenant is not null) cleanup.Tenants.Remove(tenant);
            await cleanup.SaveChangesAsync();
        }
    }
    [SqlServerFact]
    public async Task SqlServer_concurrent_membership_additions_respect_the_plan_user_limit()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set BM_SQLSERVER_TEST_CONNECTION to an approved local QA database.");

        var factoryA = new SqlServerContextFactory(connectionString);
        var factoryB = new SqlServerContextFactory(connectionString);
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var candidateA = Guid.NewGuid();
        var candidateB = Guid.NewGuid();
        var personIds = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var roleCreated = false;
        var now = DateTime.UtcNow;

        try
        {
            await using (var seed = await factoryA.CreateDbContextAsync())
            {
                if (!await seed.RoleDefinitions.AnyAsync(role => role.RoleKey == "superadmin"))
                {
                    seed.RoleDefinitions.Add(new RoleDefinitionEntity
                    {
                        RoleKey = "superadmin",
                        DisplayName = "Platform Super Administrator",
                        IsSystemRole = true,
                        IsActive = true
                    });
                    roleCreated = true;
                }

                var accountIds = new[] { actorId, ownerId, candidateA, candidateB };
                seed.Persons.AddRange(accountIds.Select((accountId, index) => new PersonEntity
                {
                    PersonId = personIds[index],
                    DisplayName = "QA Membership " + index,
                    PrimaryPhone = "+2010" + Guid.NewGuid().ToString("N")[..8],
                    CreatedAtUtc = now
                }));
                seed.UserAccounts.AddRange(accountIds.Select((accountId, index) => new UserAccountEntity
                {
                    AccountId = accountId,
                    PersonId = personIds[index],
                    AccountStatus = 1,
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    CreatedAtUtc = now
                }));
                seed.UserCredentials.AddRange(accountIds.Select(accountId => new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(),
                    AccountId = accountId,
                    CredentialType = 0,
                    CredentialHash = "qa-fixture-hash",
                    HashAlgorithm = "bcrypt-v1",
                    CreatedAtUtc = now
                }));
                seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = actorId,
                    RoleKey = "superadmin",
                    ScopeType = 0,
                    ValidFromUtc = now.AddMinutes(-1),
                    GrantedAtUtc = now,
                    GrantReason = "SQL Server integration fixture"
                });
                seed.Tenants.Add(new TenantEntity
                {
                    TenantId = tenantId,
                    TenantKey = "QA-SEAT-" + Guid.NewGuid().ToString("N")[..12],
                    Name = "Membership seat race fixture",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = now
                });
                seed.SubscriptionPlans.Add(new SubscriptionPlanEntity
                {
                    PlanId = planId,
                    Code = "QA-SEAT-" + Guid.NewGuid().ToString("N")[..8],
                    Name = "Two-seat integration plan",
                    CurrencyCode = "EGP",
                    MonthlyPrice = 100,
                    AnnualPrice = 1000,
                    MaxUsers = 2,
                    IsActive = true,
                    CreatedAtUtc = now
                });
                seed.Subscriptions.Add(new SubscriptionEntity
                {
                    SubscriptionId = subscriptionId,
                    TenantId = tenantId,
                    PlanId = planId,
                    BillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = SubscriptionStatus.Active,
                    PriceAmount = 100,
                    CurrencyCode = "EGP",
                    StartedAtUtc = now,
                    CurrentPeriodStartUtc = now,
                    CurrentPeriodEndUtc = now.AddMonths(1),
                    CreatedAtUtc = now
                });
                seed.TenantMemberships.Add(new TenantMembershipEntity
                {
                    MembershipId = Guid.NewGuid(),
                    TenantId = tenantId,
                    AccountId = ownerId,
                    Role = TenantMembershipRole.Owner,
                    Status = TenantMembershipStatus.Active,
                    CreatedAtUtc = now,
                    JoinedAtUtc = now
                });
                await seed.SaveChangesAsync();
            }

            var serviceA = new TenantMembershipManagementService(
                factoryA, NullLogger<TenantMembershipManagementService>.Instance);
            var serviceB = new TenantMembershipManagementService(
                factoryB, NullLogger<TenantMembershipManagementService>.Instance);

            var results = await Task.WhenAll(
                serviceA.AddOrReactivateAsync(actorId, tenantId, candidateA, TenantMembershipRole.Viewer),
                serviceB.AddOrReactivateAsync(actorId, tenantId, candidateB, TenantMembershipRole.Viewer));

            Assert.Single(results.Where(result => result.Success));
            Assert.Single(results.Where(result => !result.Success));

            await using var verify = await factoryA.CreateDbContextAsync();
            Assert.Equal(2, await verify.TenantMemberships.CountAsync(item =>
                item.TenantId == tenantId && item.Status == TenantMembershipStatus.Active));
        }
        finally
        {
            await using var cleanup = await factoryA.CreateDbContextAsync();
            var memberships = await cleanup.TenantMemberships.Where(item => item.TenantId == tenantId).ToListAsync();
            cleanup.TenantMemberships.RemoveRange(memberships);
            await cleanup.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM dbo.TenantAuditEvents WHERE TenantId = {tenantId}");
            var assignment = await cleanup.UserRoleAssignments.SingleOrDefaultAsync(item => item.AccountId == actorId);
            if (assignment is not null) cleanup.UserRoleAssignments.Remove(assignment);
            var credentials = await cleanup.UserCredentials.Where(item =>
                item.AccountId == actorId || item.AccountId == ownerId ||
                item.AccountId == candidateA || item.AccountId == candidateB).ToListAsync();
            cleanup.UserCredentials.RemoveRange(credentials);
            var accounts = await cleanup.UserAccounts.Where(item =>
                item.AccountId == actorId || item.AccountId == ownerId ||
                item.AccountId == candidateA || item.AccountId == candidateB).ToListAsync();
            cleanup.UserAccounts.RemoveRange(accounts);
            var persons = await cleanup.Persons.Where(item => personIds.Contains(item.PersonId)).ToListAsync();
            cleanup.Persons.RemoveRange(persons);
            var subscription = await cleanup.Subscriptions.SingleOrDefaultAsync(item => item.SubscriptionId == subscriptionId);
            if (subscription is not null) cleanup.Subscriptions.Remove(subscription);
            var plan = await cleanup.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == planId);
            if (plan is not null) cleanup.SubscriptionPlans.Remove(plan);
            var tenant = await cleanup.Tenants.SingleOrDefaultAsync(item => item.TenantId == tenantId);
            if (tenant is not null) cleanup.Tenants.Remove(tenant);
            if (roleCreated)
            {
                var role = await cleanup.RoleDefinitions.SingleOrDefaultAsync(item => item.RoleKey == "superadmin");
                if (role is not null) cleanup.RoleDefinitions.Remove(role);
            }
            await cleanup.SaveChangesAsync();
        }
    }
    [SqlServerFact]
    public async Task SqlServer_independent_platform_instances_cannot_review_the_same_payment_twice()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set BM_SQLSERVER_TEST_CONNECTION to an approved local QA database.");

        var factoryA = new SqlServerContextFactory(connectionString);
        var factoryB = new SqlServerContextFactory(connectionString);
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var roleCreated = false;
        var now = DateTime.UtcNow;

        try
        {
            await using (var seed = await factoryA.CreateDbContextAsync())
            {
                if (!await seed.RoleDefinitions.AnyAsync(role => role.RoleKey == "superadmin"))
                {
                    seed.RoleDefinitions.Add(new RoleDefinitionEntity
                    {
                        RoleKey = "superadmin",
                        DisplayName = "Platform Super Administrator",
                        IsSystemRole = true,
                        IsActive = true
                    });
                    roleCreated = true;
                }

                seed.Persons.Add(new PersonEntity
                {
                    PersonId = personId,
                    DisplayName = "QA Payment Review Actor",
                    PrimaryPhone = "+2011" + Guid.NewGuid().ToString("N")[..8],
                    CreatedAtUtc = now
                });
                seed.UserAccounts.Add(new UserAccountEntity
                {
                    AccountId = actorId,
                    PersonId = personId,
                    AccountStatus = 1,
                    SecurityStamp = Guid.NewGuid().ToString("N"),
                    CreatedAtUtc = now
                });
                seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(),
                    AccountId = actorId,
                    RoleKey = "superadmin",
                    ScopeType = 0,
                    ValidFromUtc = now.AddMinutes(-1),
                    GrantedAtUtc = now,
                    GrantReason = "SQL payment review race fixture"
                });
                seed.Tenants.Add(new TenantEntity
                {
                    TenantId = tenantId,
                    TenantKey = "QA-REVIEW-" + Guid.NewGuid().ToString("N")[..10],
                    Name = "Payment review race fixture",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = now
                });
                seed.SubscriptionPlans.Add(new SubscriptionPlanEntity
                {
                    PlanId = planId,
                    Code = "QA-REVIEW-" + Guid.NewGuid().ToString("N")[..8],
                    Name = "Payment review race plan",
                    CurrencyCode = "EGP",
                    MonthlyPrice = 100,
                    AnnualPrice = 1000,
                    IsActive = true,
                    CreatedAtUtc = now
                });
                seed.Subscriptions.Add(new SubscriptionEntity
                {
                    SubscriptionId = subscriptionId,
                    TenantId = tenantId,
                    PlanId = planId,
                    BillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = SubscriptionStatus.PastDue,
                    PriceAmount = 100,
                    CurrencyCode = "EGP",
                    StartedAtUtc = now.AddDays(-31),
                    CurrentPeriodStartUtc = now.AddDays(-31),
                    CurrentPeriodEndUtc = now.AddDays(-1),
                    GraceEndsAtUtc = now.AddDays(6),
                    CreatedAtUtc = now.AddDays(-31)
                });
                seed.Licenses.Add(new LicenseEntity
                {
                    LicenseId = Guid.NewGuid(),
                    TenantId = tenantId,
                    SubscriptionId = subscriptionId,
                    LicenseCode = Convert.ToHexString(Guid.NewGuid().ToByteArray()) + Convert.ToHexString(Guid.NewGuid().ToByteArray()),
                    Status = LicenseStatus.Expired,
                    IssuedAtUtc = now.AddDays(-31),
                    ValidFromUtc = now.AddDays(-31),
                    ValidUntilUtc = now.AddDays(-1)
                });
                seed.ManualPayments.Add(new ManualPaymentEntity
                {
                    PaymentId = paymentId,
                    TenantId = tenantId,
                    SubscriptionId = subscriptionId,
                    Amount = 100,
                    CurrencyCode = "EGP",
                    Method = ManualPaymentMethod.BankTransfer,
                    RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = ManualPaymentStatus.PendingReview,
                    SubmittedAtUtc = now,
                    CreatedAtUtc = now
                });
                await seed.SaveChangesAsync();
            }

            var environment = new IntegrationTestWebHostEnvironment();
            var serviceA = new TenantBillingService(
                factoryA, environment, NullLogger<TenantBillingService>.Instance);
            var serviceB = new TenantBillingService(
                factoryB, environment, NullLogger<TenantBillingService>.Instance);

            var outcomes = await Task.WhenAll(
                serviceA.ReviewPaymentAsync(paymentId, actorId, approve: true, "Approved by QA instance A."),
                serviceB.ReviewPaymentAsync(paymentId, actorId, approve: false, "Rejected by QA instance B."));

            Assert.Single(outcomes.Where(result => result.Success));
            Assert.Single(outcomes.Where(result => !result.Success && result.Error == "PaymentAlreadyReviewed"));

            await using var verify = await factoryA.CreateDbContextAsync();
            var payment = await verify.ManualPayments.SingleAsync(item => item.PaymentId == paymentId);
            var subscription = await verify.Subscriptions.SingleAsync(item => item.SubscriptionId == subscriptionId);
            var license = await verify.Licenses.SingleAsync(item => item.SubscriptionId == subscriptionId);
            if (payment.Status == ManualPaymentStatus.Approved)
            {
                Assert.Equal(SubscriptionStatus.Active, subscription.Status);
                Assert.Equal(LicenseStatus.Active, license.Status);
            }
            else
            {
                Assert.Equal(ManualPaymentStatus.Rejected, payment.Status);
                Assert.Equal(SubscriptionStatus.PastDue, subscription.Status);
                Assert.Equal(LicenseStatus.Expired, license.Status);
            }
        }
        finally
        {
            await using var cleanup = await factoryA.CreateDbContextAsync();
            await cleanup.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM dbo.TenantAuditEvents WHERE TenantId = {tenantId}");
            var payment = await cleanup.ManualPayments.SingleOrDefaultAsync(item => item.PaymentId == paymentId);
            if (payment is not null) cleanup.ManualPayments.Remove(payment);
            var license = await cleanup.Licenses.SingleOrDefaultAsync(item => item.SubscriptionId == subscriptionId);
            if (license is not null) cleanup.Licenses.Remove(license);
            var subscription = await cleanup.Subscriptions.SingleOrDefaultAsync(item => item.SubscriptionId == subscriptionId);
            if (subscription is not null) cleanup.Subscriptions.Remove(subscription);
            var plan = await cleanup.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == planId);
            if (plan is not null) cleanup.SubscriptionPlans.Remove(plan);
            var tenant = await cleanup.Tenants.SingleOrDefaultAsync(item => item.TenantId == tenantId);
            if (tenant is not null) cleanup.Tenants.Remove(tenant);
            var assignment = await cleanup.UserRoleAssignments.SingleOrDefaultAsync(item =>
                item.AccountId == actorId && item.GrantReason == "SQL payment review race fixture");
            if (assignment is not null) cleanup.UserRoleAssignments.Remove(assignment);
            var account = await cleanup.UserAccounts.SingleOrDefaultAsync(item => item.AccountId == actorId);
            if (account is not null) cleanup.UserAccounts.Remove(account);
            var person = await cleanup.Persons.SingleOrDefaultAsync(item => item.PersonId == personId);
            if (person is not null) cleanup.Persons.Remove(person);
            if (roleCreated)
            {
                var role = await cleanup.RoleDefinitions.SingleOrDefaultAsync(item => item.RoleKey == "superadmin");
                if (role is not null) cleanup.RoleDefinitions.Remove(role);
            }
            await cleanup.SaveChangesAsync();
        }
    }

    private sealed class IntegrationTestWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BuildingManagement.SqlServerIntegration";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "bm-qa-wwwroot");
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

}
