using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile Platform endpoints (S07): demo-request listing with filters,
/// paging clamp and no-store headers, demo-request status updates, the superadmin
/// overview counters, and the subscription list, including their guards.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobilePlatformCoverageS07Tests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task SeedDemoRequestsAsync(MobilePlatformHostCoverageS07 host)
    {
        await using var db = host.NewDbContext();
        db.DemoRequests.Add(new DemoRequestEntity
        {
            DemoRequestId = Guid.NewGuid(), Name = "New lead", Organization = "Org A", Email = "a@example.com",
            Status = DemoRequestStatus.New, SubmittedAtUtc = DateTime.UtcNow.AddHours(-2)
        });
        db.DemoRequests.Add(new DemoRequestEntity
        {
            DemoRequestId = Guid.NewGuid(), Name = "Contacted lead", Organization = "Org B", Email = "b@example.com",
            Status = DemoRequestStatus.Contacted, SubmittedAtUtc = DateTime.UtcNow.AddHours(-1)
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task Demo_requests_list_clamps_paging_filters_and_sets_no_store_headers()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedDemoRequestsAsync(host);
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/demo-requests?page=0&pageSize=500");
        var filtered = await host.Client.GetAsync("/api/v1/mobile/superadmin/demo-requests?status=1&page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("no-cache", response.Headers.Pragma.ToString());
        var payload = await ReadJsonAsync(response);
        Assert.Equal(2, payload.GetProperty("total").GetInt32());
        Assert.Equal(1, payload.GetProperty("page").GetInt32());
        Assert.Equal(50, payload.GetProperty("pageSize").GetInt32());
        var filteredPayload = await ReadJsonAsync(filtered);
        Assert.Equal(1, filteredPayload.GetProperty("total").GetInt32());
        Assert.Equal("Contacted lead", filteredPayload.GetProperty("items")[0].GetProperty("name").GetString());
    }

    [Fact]
    public async Task Demo_requests_list_rejects_unknown_status_and_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignInAsSuperAdmin();
        var invalidStatus = await host.Client.GetAsync("/api/v1/mobile/superadmin/demo-requests?status=99&page=1&pageSize=10");

        host.SignIn("admin");
        var forbidden = await host.Client.GetAsync("/api/v1/mobile/superadmin/demo-requests?page=1&pageSize=10");

        Assert.Equal(HttpStatusCode.BadRequest, invalidStatus.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Demo_request_status_update_validates_updates_and_audits()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedDemoRequestsAsync(host);
        Guid requestId;
        await using (var db = host.NewDbContext())
            requestId = (await db.DemoRequests.SingleAsync(item => item.Status == DemoRequestStatus.New)).DemoRequestId;
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PatchAsJsonAsync($"/api/v1/mobile/superadmin/demo-requests/{requestId:D}/status", new { status = 99 });
        var missing = await host.Client.PatchAsJsonAsync($"/api/v1/mobile/superadmin/demo-requests/{Guid.NewGuid():D}/status", new { status = 1 });
        var ok = await host.Client.PatchAsJsonAsync($"/api/v1/mobile/superadmin/demo-requests/{requestId:D}/status", new { status = 2 });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal(2, (await ReadJsonAsync(ok)).GetProperty("status").GetInt32());
        await using var verifyDb = host.NewDbContext();
        Assert.Equal(DemoRequestStatus.Qualified, (await verifyDb.DemoRequests.SingleAsync(item => item.DemoRequestId == requestId)).Status);
        host.Audit.Verify(item => item.LogAsync("saas.demo-request.status-updated",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Demo_request_status_update_maps_concurrency_conflict()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedDemoRequestsAsync(host);
        Guid requestId;
        await using (var db = host.NewDbContext())
            requestId = (await db.DemoRequests.FirstAsync()).DemoRequestId;
        host.SignInAsSuperAdmin();
        host.DbFactory.ThrowConcurrencyOnSave = true;

        var response = await host.Client.PatchAsJsonAsync(
            $"/api/v1/mobile/superadmin/demo-requests/{requestId:D}/status", new { status = 1 });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("demo_request_changed_retry", (await ReadJsonAsync(response)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Overview_returns_platform_counters_and_forbids_unauthorized_roles()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var planId = Guid.NewGuid();
        await using (var db = host.NewDbContext())
        {
            db.Tenants.Add(new TenantEntity { TenantId = Guid.NewGuid(), TenantKey = "t1", Name = "T1", Status = TenantStatus.Active });
            db.Tenants.Add(new TenantEntity { TenantId = Guid.NewGuid(), TenantKey = "t2", Name = "T2", Status = TenantStatus.Active, IsDemo = true });
            db.Tenants.Add(new TenantEntity { TenantId = Guid.NewGuid(), TenantKey = "t3", Name = "T3", Status = TenantStatus.Suspended });
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = planId, Status = SubscriptionStatus.Active });
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = planId, Status = SubscriptionStatus.Active });
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = planId, Status = SubscriptionStatus.Trial });
            await db.SaveChangesAsync();
        }
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/overview");
        host.SignIn("admin");
        var forbidden = await host.Client.GetAsync("/api/v1/mobile/superadmin/overview");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal(3, payload.GetProperty("totalTenants").GetInt32());
        Assert.Equal(2, payload.GetProperty("activeTenants").GetInt32());
        Assert.Equal(1, payload.GetProperty("demoTenants").GetInt32());
        Assert.Equal(3, payload.GetProperty("totalSubscriptions").GetInt32());
        Assert.Equal(2, payload.GetProperty("activeSubscriptions").GetInt32());
        Assert.Equal(1, payload.GetProperty("trialSubscriptions").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }

    [Fact]
    public async Task Subscriptions_list_joins_tenant_and_plan_and_requires_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var tenantId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        await using (var db = host.NewDbContext())
        {
            db.Tenants.Add(new TenantEntity { TenantId = tenantId, TenantKey = "acme", Name = "Acme", Status = TenantStatus.Active });
            db.SubscriptionPlans.Add(new SubscriptionPlanEntity { PlanId = planId, Code = "PRO", Name = "Pro plan" });
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = planId,
                Status = SubscriptionStatus.Active, BillingCycle = SubscriptionBillingCycle.Monthly,
                PriceAmount = 99m, CurrencyCode = "EGP", CurrentPeriodEndUtc = DateTime.UtcNow.AddDays(10),
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/subscriptions");
        host.SignIn("admin");
        var forbidden = await host.Client.GetAsync("/api/v1/mobile/superadmin/subscriptions");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var item = (await ReadJsonAsync(response)).GetProperty("items")[0];
        Assert.Equal("Acme", item.GetProperty("tenantName").GetString());
        Assert.Equal("Pro plan", item.GetProperty("planName").GetString());
        Assert.Equal("Active", item.GetProperty("subscriptionStatus").GetString());
        Assert.Equal("Monthly", item.GetProperty("billingCycle").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, forbidden.StatusCode);
    }
}
