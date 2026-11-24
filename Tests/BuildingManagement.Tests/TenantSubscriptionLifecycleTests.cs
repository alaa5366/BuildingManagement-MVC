using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantSubscriptionLifecycleTests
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

    private static IConfiguration Configuration(int graceDays = 7, bool readOnlyDuringGrace = true) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Saas:GracePeriodDays"] = graceDays.ToString(),
            ["Saas:ReadOnlyDuringGrace"] = readOnlyDuringGrace.ToString(),
            ["Saas:LifecycleIntervalHours"] = "1"
        }).Build();

    private static async Task<(Guid TenantId, Guid TrialSubscriptionId, Guid TrialLicenseId, Guid ActiveSubscriptionId, Guid ActiveLicenseId)> SeedAsync(Factory factory)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var trialSubscriptionId = Guid.NewGuid();
        var trialLicenseId = Guid.NewGuid();
        var activeSubscriptionId = Guid.NewGuid();
        var activeLicenseId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "LIFECYCLE-TEST",
            Name = "Lifecycle Test",
            Status = TenantStatus.Active,
            CreatedAtUtc = now.AddDays(-30)
        });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId,
            Code = "LIFECYCLE-PLAN",
            Name = "Lifecycle Plan",
            CurrencyCode = "EGP",
            MonthlyPrice = 100m,
            AnnualPrice = 1000m,
            IsActive = true,
            CreatedAtUtc = now.AddDays(-30)
        });
        db.Subscriptions.AddRange(
            new SubscriptionEntity
            {
                SubscriptionId = trialSubscriptionId,
                TenantId = tenantId,
                PlanId = planId,
                BillingCycle = SubscriptionBillingCycle.Trial,
                Status = SubscriptionStatus.Trial,
                PriceAmount = 0m,
                CurrencyCode = "EGP",
                StartedAtUtc = now.AddDays(-20),
                CurrentPeriodStartUtc = now.AddDays(-20),
                CurrentPeriodEndUtc = now.AddDays(-6),
                TrialStartedAtUtc = now.AddDays(-20),
                TrialEndsAtUtc = now.AddDays(-6),
                CreatedAtUtc = now.AddDays(-20)
            },
            new SubscriptionEntity
            {
                SubscriptionId = activeSubscriptionId,
                TenantId = tenantId,
                PlanId = planId,
                BillingCycle = SubscriptionBillingCycle.Monthly,
                Status = SubscriptionStatus.Active,
                PriceAmount = 100m,
                CurrencyCode = "EGP",
                StartedAtUtc = now.AddDays(-40),
                CurrentPeriodStartUtc = now.AddDays(-40),
                CurrentPeriodEndUtc = now.AddDays(-2),
                CreatedAtUtc = now.AddDays(-10)
            });
        db.Licenses.AddRange(
            new LicenseEntity
            {
                LicenseId = trialLicenseId,
                TenantId = tenantId,
                SubscriptionId = trialSubscriptionId,
                LicenseCode = "TRIAL-LIFECYCLE",
                Status = LicenseStatus.Active,
                IssuedAtUtc = now.AddDays(-20),
                ValidFromUtc = now.AddDays(-20),
                ValidUntilUtc = now.AddDays(-6)
            },
            new LicenseEntity
            {
                LicenseId = activeLicenseId,
                TenantId = tenantId,
                SubscriptionId = activeSubscriptionId,
                LicenseCode = "PAID-LIFECYCLE",
                Status = LicenseStatus.Active,
                IssuedAtUtc = now.AddDays(-40),
                ValidFromUtc = now.AddDays(-40),
                ValidUntilUtc = now.AddDays(-2)
            });
        await db.SaveChangesAsync();
        return (tenantId, trialSubscriptionId, trialLicenseId, activeSubscriptionId, activeLicenseId);
    }

    [Fact]
    public async Task Lifecycle_expires_trial_and_moves_paid_subscription_into_read_only_grace_without_deleting_data()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var lifecycle = new TenantSubscriptionLifecycleService(
            factory, Configuration(graceDays: 7), NullLogger<TenantSubscriptionLifecycleService>.Instance);

        var changed = await lifecycle.ProcessLifecycleAsync();
        Assert.Equal(2, changed);

        await using var db = factory.CreateDbContext();
        var trial = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.TrialSubscriptionId);
        Assert.Equal(SubscriptionStatus.Expired, trial.Status);
        var trialLicense = await db.Licenses.SingleAsync(item => item.LicenseId == seed.TrialLicenseId);
        Assert.Equal(LicenseStatus.Expired, trialLicense.Status);

        var paid = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.ActiveSubscriptionId);
        Assert.Equal(SubscriptionStatus.PastDue, paid.Status);
        Assert.Equal(paid.CurrentPeriodEndUtc.AddDays(7), paid.GraceEndsAtUtc);
        var paidLicense = await db.Licenses.SingleAsync(item => item.LicenseId == seed.ActiveLicenseId);
        Assert.Equal(LicenseStatus.Active, paidLicense.Status);

        Assert.Equal(1, await db.Tenants.CountAsync());
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Subscription.TrialExpired");
        Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Subscription.EnteredReadOnlyGracePeriod");

        var access = new TenantSubscriptionAccessService(factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        var decision = await access.EvaluateAsync(seed.TenantId);
        Assert.True(decision.ReadOnly);
        Assert.Equal("PaymentGracePeriod", decision.Reason);
    }

    [Fact]
    public async Task Grace_period_write_access_is_configurable_and_expired_subscription_is_read_only()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            var subscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.ActiveSubscriptionId);
            subscription.Status = SubscriptionStatus.PastDue;
            subscription.GraceEndsAtUtc = DateTime.UtcNow.AddDays(2);
            await db.SaveChangesAsync();
        }

        var readOnlyAccess = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration(readOnlyDuringGrace: true));
        Assert.True((await readOnlyAccess.EvaluateAsync(seed.TenantId)).ReadOnly);

        var fullAccessDuringGrace = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration(readOnlyDuringGrace: false));
        Assert.False((await fullAccessDuringGrace.EvaluateAsync(seed.TenantId)).ReadOnly);

        await using (var db = factory.CreateDbContext())
        {
            var subscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.ActiveSubscriptionId);
            subscription.Status = SubscriptionStatus.Expired;
            subscription.GraceEndsAtUtc = null;
            await db.SaveChangesAsync();
        }

        var expiredAccess = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        Assert.True((await expiredAccess.EvaluateAsync(seed.TenantId)).ReadOnly);
    }
    [Fact]
    public async Task Read_only_middleware_blocks_business_writes_but_keeps_payment_submission_available()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            var subscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.ActiveSubscriptionId);
            subscription.Status = SubscriptionStatus.Expired;
            await db.SaveChangesAsync();
        }

        var access = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        var middleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => Task.CompletedTask,
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);

        var blocked = new DefaultHttpContext();
        blocked.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("tenant_id", seed.TenantId.ToString("D"))
        }, "test"));
        blocked.Request.Method = HttpMethods.Post;
        blocked.Request.Path = "/Buildings/Delete";
        blocked.Response.Body = new MemoryStream();
        var nextCalled = false;
        var blockingMiddleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);

        await blockingMiddleware.InvokeAsync(blocked, access);
        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status423Locked, blocked.Response.StatusCode);
        Assert.Equal("SubscriptionReadOnly", blocked.Items["TenantAccessReason"]);
        Assert.Equal("ReadOnly", blocked.Response.Headers["X-Tenant-Access-Mode"].ToString());

        var payment = new DefaultHttpContext();
        payment.User = blocked.User;
        payment.Request.Method = HttpMethods.Post;
        payment.Request.Path = "/TenantBilling/SubmitPayment";
        payment.Response.Body = new MemoryStream();
        var paymentNextCalled = false;
        var paymentMiddleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => { paymentNextCalled = true; return Task.CompletedTask; },
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);

        await paymentMiddleware.InvokeAsync(payment, access);
        Assert.True(paymentNextCalled);
    }
    [Fact]
    public async Task Unassigned_building_is_always_denied_to_customer_sessions_even_before_first_tenant()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "legacy-unassigned-building",
                BuildingNumber = "LEGACY-01",
                Name = "Legacy Building"
            });
            await db.SaveChangesAsync();
        }

        var access = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        var nextCalled = false;
        var middleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "legacy-unassigned-building"),
            new Claim(ClaimTypes.Role, "admin")
        }, "test"));
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/Home/Index";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, access);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("BuildingNotAssignedToTenant", context.Items["TenantAccessReason"]);
    }

    [Fact]
    public async Task Platform_superadmin_can_access_unassigned_building_without_customer_subscription()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "platform-unassigned-building",
                BuildingNumber = "PLATFORM-01",
                Name = "Platform Building"
            });
            await db.SaveChangesAsync();
        }

        var access = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        var nextCalled = false;
        var middleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "platform-unassigned-building"),
            new Claim(ClaimTypes.Role, "superadmin")
        }, "test"));
        context.Request.Method = HttpMethods.Post;
        context.Request.Path = "/Buildings/Assign";
        context.Response.Body = new MemoryStream();

        await middleware.InvokeAsync(context, access);

        Assert.True(nextCalled);
        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Assigned_building_requires_matching_signed_tenant_context()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity
            {
                Id = "tenant-building",
                BuildingNumber = "TENANT-01",
                Name = "Tenant Building",
                TenantId = seed.TenantId
            });
            await db.SaveChangesAsync();
        }

        var access = new TenantSubscriptionAccessService(
            factory, new MemoryCache(new MemoryCacheOptions()), Configuration());
        var nextCalled = false;
        var middleware = new TenantSubscriptionReadOnlyMiddleware(
            _ => { nextCalled = true; return Task.CompletedTask; },
            NullLogger<TenantSubscriptionReadOnlyMiddleware>.Instance,
            factory);
        var context = new DefaultHttpContext();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "tenant-building")
        }, "test"));
        context.Request.Method = HttpMethods.Get;
        context.Request.Path = "/Home/Index";

        await middleware.InvokeAsync(context, access);

        Assert.False(nextCalled);
        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

}
