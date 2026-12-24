using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile Tenants endpoints (S07): subscription-term extension and tenant
/// suspension/reactivation through the real platform services on an InMemory store,
/// including validation, conflict, and authorization branches.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobileTenantsCoverageS07Tests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static async Task<Guid> SeedTenantAsync(MobilePlatformHostCoverageS07 host)
    {
        var tenantId = Guid.NewGuid();
        await using var db = host.NewDbContext();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId, TenantKey = "acme", Name = "Acme", Status = TenantStatus.Active,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = tenantId, PlanId = Guid.NewGuid(),
            Status = SubscriptionStatus.Active, BillingCycle = SubscriptionBillingCycle.Annual,
            CurrentPeriodStartUtc = DateTime.UtcNow.AddDays(-30),
            CurrentPeriodEndUtc = DateTime.UtcNow.AddDays(5),
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return tenantId;
    }

    [Fact]
    public async Task Extend_tenant_extends_subscription_and_audits()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var tenantId = await SeedTenantAsync(host);
        host.SignInAsSuperAdmin();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/extend",
            new { days = 30, reason = "Annual renewal extension" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, (await ReadJsonAsync(response)).GetProperty("extended").GetInt32());
        await using var db = host.NewDbContext();
        var subscription = await db.Subscriptions.SingleAsync();
        Assert.True(subscription.CurrentPeriodEndUtc > DateTime.UtcNow.AddDays(34));
        host.Audit.Verify(item => item.LogAsync("saas.tenant.extended",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Extend_tenant_reports_invalid_request_and_unavailable_tenant()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var tenantId = await SeedTenantAsync(host);
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/extend",
            new { days = 0, reason = "too short" });
        var unknown = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{Guid.NewGuid():D}/extend",
            new { days = 30, reason = "Annual renewal extension" });

        Assert.Equal(HttpStatusCode.Conflict, invalid.StatusCode);
        Assert.Equal("InvalidRequest", (await ReadJsonAsync(invalid)).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Conflict, unknown.StatusCode);
        Assert.Equal("TenantUnavailable", (await ReadJsonAsync(unknown)).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Tenant_status_suspends_and_reactivates_with_audit()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var tenantId = await SeedTenantAsync(host);
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status", new { status = "Archived", reason = "Policy violation reason" });
        var unknownStatus = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status", new { status = "bogus", reason = "Policy violation reason" });
        var shortReason = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status", new { status = "Suspended", reason = "short" });
        var suspend = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status", new { status = "Suspended", reason = "Policy violation reason" });
        var reactivate = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status", new { status = "Active", reason = "Appeal accepted reason" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownStatus.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, shortReason.StatusCode);
        Assert.Equal("ReasonRequired", (await ReadJsonAsync(shortReason)).GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.OK, suspend.StatusCode);
        Assert.Equal("Suspended", (await ReadJsonAsync(suspend)).GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.OK, reactivate.StatusCode);
        Assert.Equal("Active", (await ReadJsonAsync(reactivate)).GetProperty("status").GetString());
        await using var db = host.NewDbContext();
        Assert.Equal(TenantStatus.Active, (await db.Tenants.SingleAsync()).Status);
        host.Audit.Verify(item => item.LogAsync("saas.tenant.suspended",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
        host.Audit.Verify(item => item.LogAsync("saas.tenant.reactivated",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Tenant_endpoints_forbid_unknown_actor_and_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var tenantId = await SeedTenantAsync(host);
        host.SignInAsSuperAdmin();
        host.Client.DefaultRequestHeaders.Remove("X-Test-UserId");
        host.Client.DefaultRequestHeaders.Add("X-Test-UserId", "not-a-guid");

        var extendWithBadActor = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/extend",
            new { days = 30, reason = "Annual renewal extension" });
        var statusWithBadActor = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status",
            new { status = "Suspended", reason = "Policy violation reason" });

        host.SignIn("admin");
        var extendForbidden = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/extend",
            new { days = 30, reason = "Annual renewal extension" });
        var statusForbidden = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/tenants/{tenantId:D}/status",
            new { status = "Suspended", reason = "Policy violation reason" });

        Assert.Equal(HttpStatusCode.Forbidden, extendWithBadActor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, statusWithBadActor.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, extendForbidden.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, statusForbidden.StatusCode);
    }
}
