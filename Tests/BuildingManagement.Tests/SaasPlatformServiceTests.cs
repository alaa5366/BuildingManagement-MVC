using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class SaasPlatformServiceTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private static SaasPlatformQueryService CreateQueryService(Factory factory) => new(factory);
    private static SaasPlatformPlanService CreatePlanService(Factory factory) => new(factory);
    private static DemoRequestService CreateDemoRequestService(Factory factory) =>
        new(factory, NullLogger<DemoRequestService>.Instance);

    [Fact]
    public async Task Tenant_overview_orders_by_creation_and_includes_counts_and_latest_subscription()
    {
        var factory = new Factory();
        var now = DateTime.UtcNow;
        var olderTenantId = Guid.NewGuid();
        var newerTenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.Tenants.AddRange(
                new TenantEntity { TenantId = olderTenantId, TenantKey = "OLD", Name = "Old Tenant", Status = TenantStatus.Active, CreatedAtUtc = now.AddDays(-2) },
                new TenantEntity { TenantId = newerTenantId, TenantKey = "NEW", Name = "New Tenant", Status = TenantStatus.Suspended, CreatedAtUtc = now.AddDays(-1) });
            db.Buildings.AddRange(
                new BuildingEntity { Id = "b1", Name = "One", BuildingNumber = "1", TenantId = olderTenantId },
                new BuildingEntity { Id = "b2", Name = "Two", BuildingNumber = "2", TenantId = olderTenantId },
                new BuildingEntity { Id = "b3", Name = "Three", BuildingNumber = "3", TenantId = newerTenantId },
                new BuildingEntity { Id = "b4", Name = "Four", BuildingNumber = "4" });
            db.TenantMemberships.AddRange(
                new TenantMembershipEntity { MembershipId = Guid.NewGuid(), TenantId = olderTenantId, AccountId = Guid.NewGuid(), Role = TenantMembershipRole.Owner, Status = TenantMembershipStatus.Active, CreatedAtUtc = now },
                new TenantMembershipEntity { MembershipId = Guid.NewGuid(), TenantId = olderTenantId, AccountId = Guid.NewGuid(), Role = TenantMembershipRole.Viewer, Status = TenantMembershipStatus.Active, CreatedAtUtc = now });
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity
            {
                PlanId = planId, Code = "PLAN", Name = "Plan One", CurrencyCode = "EGP",
                MonthlyPrice = 10m, CreatedAtUtc = now
            });
            db.Subscriptions.AddRange(
                new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = olderTenantId, PlanId = planId, Status = SubscriptionStatus.Trial, CreatedAtUtc = now.AddDays(-1) },
                new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = olderTenantId, PlanId = planId, Status = SubscriptionStatus.Active, CreatedAtUtc = now });
            await db.SaveChangesAsync();
        }

        var overview = await CreateQueryService(factory).GetTenantOverviewAsync();

        Assert.Equal(2, overview.Tenants.Count);
        Assert.Equal(newerTenantId, overview.Tenants[0].TenantId);
        var older = Assert.Single(overview.Tenants, item => item.TenantId == olderTenantId);
        Assert.Equal(2, older.BuildingCount);
        Assert.Equal(2, older.MembershipCount);
        Assert.Equal("Active", older.SubscriptionStatus);
        Assert.Equal("Plan One", older.PlanName);
        var newer = Assert.Single(overview.Tenants, item => item.TenantId == newerTenantId);
        Assert.Equal(1, newer.BuildingCount);
        Assert.Equal(0, newer.MembershipCount);
        Assert.Equal("None", newer.SubscriptionStatus);
        Assert.Equal("Suspended", newer.Status);
    }

    [Fact]
    public async Task Provision_options_include_only_active_plans_and_unassigned_buildings()
    {
        var factory = new Factory();
        var activePlanId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.SubscriptionPlans.AddRange(
                new SubscriptionPlanEntity { PlanId = activePlanId, Code = "ACTIVE", Name = "Active Plan", IsActive = true, SortOrder = 2, CreatedAtUtc = DateTime.UtcNow },
                new SubscriptionPlanEntity { PlanId = Guid.NewGuid(), Code = "INACTIVE", Name = "Inactive Plan", IsActive = false, SortOrder = 1, CreatedAtUtc = DateTime.UtcNow });
            db.Buildings.AddRange(
                new BuildingEntity { Id = "free", Name = "Free", BuildingNumber = "2" },
                new BuildingEntity { Id = "taken", Name = "Taken", BuildingNumber = "1", TenantId = Guid.NewGuid() });
            await db.SaveChangesAsync();
        }

        var model = new SaasTenantProvisionVm
        {
            PlanId = activePlanId,
            BuildingIds = new List<string> { "free" }
        };
        await CreateQueryService(factory).PopulateProvisionOptionsAsync(model);

        var plan = Assert.Single(model.PlanOptions);
        Assert.Equal(activePlanId.ToString("D"), plan.Value);
        Assert.True(plan.Selected);
        Assert.Empty(model.OwnerOptions);
        var building = Assert.Single(model.BuildingOptions);
        Assert.Equal("free", building.Value);
        Assert.True(building.Selected);
    }

    [Fact]
    public async Task Tenant_details_include_buildings_members_subscriptions_and_audit_events()
    {
        var factory = new Factory();
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.Tenants.Add(new TenantEntity { TenantId = tenantId, TenantKey = "DETAIL", Name = "Detail Tenant", Status = TenantStatus.Active, CreatedAtUtc = now });
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Seven", BuildingNumber = "7", TenantId = tenantId });
            db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "AliceMember", PrimaryEmail = "alice@example.test", PrimaryPhone = "01000000001", CreatedAtUtc = now });
            db.UserAccounts.Add(new UserAccountEntity { AccountId = accountId, PersonId = personId, AccountStatus = 1, NormalizedEmail = "ALICE@EXAMPLE.TEST", CreatedAtUtc = now });
            db.TenantMemberships.Add(new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(), TenantId = tenantId, AccountId = accountId,
                Role = TenantMembershipRole.Administrator, Status = TenantMembershipStatus.Active, CreatedAtUtc = now
            });
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity { PlanId = planId, Code = "PRO", Name = "Pro Plan", CreatedAtUtc = now });
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = planId,
                Status = SubscriptionStatus.Active, BillingCycle = SubscriptionBillingCycle.Monthly,
                PriceAmount = 50m, CurrencyCode = "EGP", CurrentPeriodEndUtc = now.AddDays(30), CreatedAtUtc = now
            });
            db.TenantAuditEvents.Add(new TenantAuditEventEntity
            {
                TenantAuditEventId = Guid.NewGuid(), TenantId = tenantId, OccurredAtUtc = now,
                EventType = "Tenant.Created", ResourceType = "Tenant", ResourceReference = tenantId.ToString("D")
            });
            await db.SaveChangesAsync();
        }

        var model = await CreateQueryService(factory).GetTenantDetailsAsync(tenantId);

        Assert.NotNull(model);
        Assert.Equal("Detail Tenant", model!.Name);
        Assert.Equal("Active", model.Status);
        Assert.Equal("7 — Seven", Assert.Single(model.Buildings));
        var member = Assert.Single(model.Members);
        Assert.Equal("AliceMember", member.DisplayName);
        Assert.Equal("ALICE@EXAMPLE.TEST", member.Email);
        Assert.Equal(TenantMembershipRole.Administrator, member.Role);
        Assert.Equal(Enum.GetValues<TenantMembershipRole>().Length, model.MembershipRoleOptions.Count);
        Assert.Empty(model.AvailableMemberOptions);
        Assert.Equal("Pro Plan", Assert.Single(model.Subscriptions).PlanName);
        Assert.Contains("Tenant.Created", Assert.Single(model.AuditEvents));
        Assert.Null(await CreateQueryService(factory).GetTenantDetailsAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Plan_catalog_lists_enabled_features_and_subscription_counts()
    {
        var factory = new Factory();
        var planId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity
            {
                PlanId = planId, Code = "CATALOG", Name = "Catalog Plan", SortOrder = 1,
                CurrencyCode = "EGP", MonthlyPrice = 10m, CreatedAtUtc = DateTime.UtcNow
            });
            db.PlanFeatures.AddRange(
                new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "reports", IsEnabled = true },
                new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "polls", IsEnabled = false });
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = planId,
                Status = SubscriptionStatus.Active, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var plan = Assert.Single(await CreatePlanService(factory).GetPlansAsync());

        Assert.Equal("CATALOG", plan.Code);
        Assert.Equal(new[] { "reports" }, plan.EnabledFeatures);
        Assert.Equal(1, plan.SubscriptionCount);
    }

    [Fact]
    public async Task Clone_plan_editor_avoids_existing_codes_and_copies_features()
    {
        var factory = new Factory();
        var planId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.SubscriptionPlans.AddRange(
                new SubscriptionPlanEntity { PlanId = planId, Code = "STARTER", Name = "Starter", CurrencyCode = "EGP", CreatedAtUtc = DateTime.UtcNow },
                new SubscriptionPlanEntity { PlanId = Guid.NewGuid(), Code = "STARTER-V2", Name = "Starter V2", CreatedAtUtc = DateTime.UtcNow });
            db.PlanFeatures.Add(new PlanFeatureEntity
            {
                PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "reports", IsEnabled = true, LimitValue = 5
            });
            await db.SaveChangesAsync();
        }

        var clone = await CreatePlanService(factory).GetCloneEditorAsync(planId);

        Assert.NotNull(clone);
        Assert.Equal("STARTER-V3", clone!.Model.Code);
        Assert.Equal("Starter (copy)", clone.Model.Name);
        Assert.Equal("STARTER", clone.SourcePlanCode);
        var reportFeature = Assert.Single(clone.Model.Features, item => item.FeatureKey == "reports");
        Assert.True(reportFeature.IsEnabled);
        Assert.Null(reportFeature.LimitValue);
        Assert.Null(await CreatePlanService(factory).GetCloneEditorAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Create_plan_persists_features_and_toggle_changes_availability()
    {
        var factory = new Factory();
        var service = CreatePlanService(factory);
        var editor = new SaasPlanEditorVm
        {
            Code = "NEW-PLAN",
            Name = "New Plan",
            CurrencyCode = "EGP",
            MonthlyPrice = 10m,
            AnnualPrice = 100m,
            Features = new List<SaasPlanFeatureEditorVm>
            {
                new() { FeatureKey = "reports", IsEnabled = true, LimitValue = 5 }
            }
        };

        var created = await service.CreatePlanAsync(editor);

        Assert.True(await service.PlanCodeExistsAsync("NEW-PLAN"));
        await using (var db = factory.CreateDbContext())
        {
            var stored = await db.SubscriptionPlans.SingleAsync(item => item.PlanId == created.PlanId);
            Assert.True(stored.IsActive);
            var feature = await db.PlanFeatures.SingleAsync(item => item.PlanId == created.PlanId);
            Assert.Equal("reports", feature.FeatureKey);
            Assert.True(feature.IsEnabled);
            Assert.Equal(5, feature.LimitValue);
        }

        var toggled = await service.ToggleStatusAsync(created.PlanId);
        Assert.NotNull(toggled);
        Assert.False(toggled!.IsActive);
        Assert.NotNull(toggled.UpdatedAtUtc);
        Assert.Null(await service.ToggleStatusAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task Demo_request_admin_index_filters_status_and_reports_counts()
    {
        var factory = new Factory();
        var now = DateTime.UtcNow;
        var olderNewId = Guid.NewGuid();
        var newerNewId = Guid.NewGuid();
        var contactedId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.DemoRequests.AddRange(
                new DemoRequestEntity { DemoRequestId = olderNewId, Name = "Older", Email = "older@example.test", Status = DemoRequestStatus.New, SubmittedAtUtc = now.AddHours(-3), PrivacyConsentAtUtc = now },
                new DemoRequestEntity { DemoRequestId = newerNewId, Name = "Newer", Email = "newer@example.test", Status = DemoRequestStatus.New, SubmittedAtUtc = now.AddHours(-1), PrivacyConsentAtUtc = now },
                new DemoRequestEntity { DemoRequestId = contactedId, Name = "Contacted", Email = "contacted@example.test", Status = DemoRequestStatus.Contacted, SubmittedAtUtc = now.AddHours(-2), PrivacyConsentAtUtc = now });
            await db.SaveChangesAsync();
        }

        var service = CreateDemoRequestService(factory);
        var all = await service.GetAdminIndexAsync(null);
        Assert.Equal(3, all.Requests.Count);
        Assert.Equal(newerNewId, all.Requests[0].DemoRequestId);
        Assert.Equal(olderNewId, all.Requests[1].DemoRequestId);
        Assert.Equal(contactedId, all.Requests[2].DemoRequestId);
        Assert.Equal(2, all.StatusCounts[DemoRequestStatus.New]);
        Assert.Equal(1, all.StatusCounts[DemoRequestStatus.Contacted]);

        var filtered = await service.GetAdminIndexAsync(DemoRequestStatus.Contacted);
        Assert.Equal(DemoRequestStatus.Contacted, filtered.StatusFilter);
        Assert.Equal(contactedId, Assert.Single(filtered.Requests).DemoRequestId);

        var invalidFilter = await service.GetAdminIndexAsync((DemoRequestStatus)99);
        Assert.Equal(3, invalidFilter.Requests.Count);
    }

    [Fact]
    public async Task Demo_request_status_update_reports_not_found_and_persists_existing_request()
    {
        var factory = new Factory();
        var requestId = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.DemoRequests.Add(new DemoRequestEntity
            {
                DemoRequestId = requestId, Name = "Request", Email = "request@example.test",
                Status = DemoRequestStatus.New, SubmittedAtUtc = DateTime.UtcNow, PrivacyConsentAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var service = CreateDemoRequestService(factory);
        var missing = await service.UpdateStatusAsync(Guid.NewGuid(), DemoRequestStatus.Closed);
        Assert.Equal(DemoRequestStatusUpdateOutcome.NotFound, missing.Outcome);
        Assert.Null(missing.Request);

        var updated = await service.UpdateStatusAsync(requestId, DemoRequestStatus.Qualified);
        Assert.Equal(DemoRequestStatusUpdateOutcome.Updated, updated.Outcome);
        Assert.NotNull(updated.Request);
        Assert.Equal(DemoRequestStatus.Qualified, updated.Request!.Status);
        Assert.NotNull(updated.Request.UpdatedAtUtc);

        await using var verify = factory.CreateDbContext();
        Assert.Equal(DemoRequestStatus.Qualified,
            (await verify.DemoRequests.SingleAsync(item => item.DemoRequestId == requestId)).Status);
    }

    [Fact]
    public async Task Tenant_overview_shows_the_effective_period_end_for_each_status()
    {
        var factory = new Factory();
        var now = DateTime.UtcNow;
        var planId = Guid.NewGuid();
        var trialTenant = Guid.NewGuid();
        var activeTenant = Guid.NewGuid();
        var pastDueTenant = Guid.NewGuid();
        await using (var db = factory.CreateDbContext())
        {
            db.Tenants.AddRange(
                new TenantEntity { TenantId = trialTenant, TenantKey = "TRIAL", Name = "Trial", Status = TenantStatus.Active, CreatedAtUtc = now },
                new TenantEntity { TenantId = activeTenant, TenantKey = "ACTIVE", Name = "Active", Status = TenantStatus.Active, CreatedAtUtc = now },
                new TenantEntity { TenantId = pastDueTenant, TenantKey = "PASTDUE", Name = "Past due", Status = TenantStatus.Active, CreatedAtUtc = now });
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity
            {
                PlanId = planId, Code = "P", Name = "Plan", CreatedAtUtc = now
            });
            db.Subscriptions.AddRange(
                new SubscriptionEntity
                {
                    SubscriptionId = Guid.NewGuid(), TenantId = trialTenant, PlanId = planId,
                    Status = SubscriptionStatus.Trial, CreatedAtUtc = now,
                    TrialEndsAtUtc = now.AddDays(5), CurrentPeriodEndUtc = now.AddDays(2)
                },
                new SubscriptionEntity
                {
                    SubscriptionId = Guid.NewGuid(), TenantId = activeTenant, PlanId = planId,
                    Status = SubscriptionStatus.Active, CreatedAtUtc = now,
                    // Stale trial end must not be shown for an active subscription.
                    TrialEndsAtUtc = now.AddDays(1), CurrentPeriodEndUtc = now.AddDays(30)
                },
                new SubscriptionEntity
                {
                    SubscriptionId = Guid.NewGuid(), TenantId = pastDueTenant, PlanId = planId,
                    Status = SubscriptionStatus.PastDue, CreatedAtUtc = now,
                    CurrentPeriodEndUtc = now.AddDays(-1), GraceEndsAtUtc = now.AddDays(3)
                });
            await db.SaveChangesAsync();
        }

        var overview = await CreateQueryService(factory).GetTenantOverviewAsync();

        Assert.Equal(now.AddDays(5), overview.Tenants.Single(x => x.TenantId == trialTenant).PeriodEndsAtUtc);
        Assert.Equal(now.AddDays(30), overview.Tenants.Single(x => x.TenantId == activeTenant).PeriodEndsAtUtc);
        Assert.Equal(now.AddDays(3), overview.Tenants.Single(x => x.TenantId == pastDueTenant).PeriodEndsAtUtc);
    }
}
