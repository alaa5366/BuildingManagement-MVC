using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile Plans platform endpoints (S07): listing plans with subscription
/// counts and enabled features, the feature catalog, plan creation validation, and the
/// activate/deactivate toggle, including their SuperAdmin guards.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobilePlansCoverageS07Tests
{
    private static async Task SeedPlanAsync(MobilePlatformHostCoverageS07 host, string code,
        string name, int sortOrder, bool isActive = true)
    {
        await using var db = host.NewDbContext();
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = Guid.NewGuid(), Code = code, Name = name, CurrencyCode = "EGP",
            MonthlyPrice = 100m, AnnualPrice = 1000m, MaxBuildings = 10, MaxUsers = 100,
            IsActive = isActive, SortOrder = sortOrder, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private sealed record PlanBody(
        string code, string name, string currencyCode,
        decimal monthlyPrice, decimal quarterlyPrice, decimal semiAnnualPrice, decimal annualPrice,
        int? maxBuildings, int? maxUsers, int sortOrder, object[] features);

    [Fact]
    public async Task Plans_list_returns_counts_and_enabled_features_ordered_by_sort_order()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedPlanAsync(host, "BASIC", "Basic", sortOrder: 2);
        await SeedPlanAsync(host, "PRO", "Pro", sortOrder: 1);
        Guid basicId;
        Guid proId;
        await using (var db = host.NewDbContext())
        {
            basicId = (await db.SubscriptionPlans.SingleAsync(item => item.Code == "BASIC")).PlanId;
            proId = (await db.SubscriptionPlans.SingleAsync(item => item.Code == "PRO")).PlanId;
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = basicId, CreatedAtUtc = DateTime.UtcNow });
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = basicId, CreatedAtUtc = DateTime.UtcNow });
            db.Subscriptions.Add(new SubscriptionEntity { SubscriptionId = Guid.NewGuid(), TenantId = Guid.NewGuid(), PlanId = proId, CreatedAtUtc = DateTime.UtcNow });
            db.PlanFeatures.Add(new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = basicId, FeatureKey = "wallet", IsEnabled = true });
            db.PlanFeatures.Add(new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = basicId, FeatureKey = "polls", IsEnabled = false });
            db.PlanFeatures.Add(new PlanFeatureEntity { PlanFeatureId = Guid.NewGuid(), PlanId = proId, FeatureKey = "polls", IsEnabled = true });
            await db.SaveChangesAsync();
        }

        host.SignInAsSuperAdmin();
        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/plans");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal(2, payload.GetArrayLength());
        Assert.Equal("PRO", payload[0].GetProperty("code").GetString());
        Assert.Equal(1, payload[0].GetProperty("subscriptionCount").GetInt32());
        Assert.Equal(new[] { "polls" }, payload[0].GetProperty("enabledFeatures").EnumerateArray().Select(item => item.GetString()).ToArray());
        Assert.Equal("BASIC", payload[1].GetProperty("code").GetString());
        Assert.Equal(2, payload[1].GetProperty("subscriptionCount").GetInt32());
        Assert.Equal(new[] { "wallet" }, payload[1].GetProperty("enabledFeatures").EnumerateArray().Select(item => item.GetString()).ToArray());
    }

    [Fact]
    public async Task Plans_list_forbids_impersonated_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignIn("superadmin", impersonated: true);

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/plans");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Feature_catalog_returns_every_known_feature()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/plans/features");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal(PlanFeatureCatalog.All.Count, payload.GetArrayLength());
        Assert.Contains(payload.EnumerateArray(), item => item.GetProperty("key").GetString() == "building_management");
    }

    [Fact]
    public async Task Feature_catalog_forbids_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignIn("admin");

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/plans/features");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Superadmin_without_buildings_permission_is_forbidden()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await using (var db = host.NewDbContext())
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.ToListAsync());
            await db.SaveChangesAsync();
        }
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/plans");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Create_plan_persists_catalog_features_and_audits()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignInAsSuperAdmin();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/plans", new
        {
            code = " pro ",
            name = " Pro plan ",
            currencyCode = "egp",
            monthlyPrice = 100m, quarterlyPrice = 250m, semiAnnualPrice = 500m, annualPrice = 1000m,
            maxBuildings = 10, maxUsers = 100, sortOrder = 3,
            features = new[] { new { key = "wallet", enabled = true, limit = 5 } }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal("PRO", payload.GetProperty("code").GetString());
        await using var db = host.NewDbContext();
        var plan = await db.SubscriptionPlans.SingleAsync();
        Assert.Equal("EGP", plan.CurrencyCode);
        Assert.Equal("Pro plan", plan.Name);
        Assert.True(plan.IsActive);
        var features = await db.PlanFeatures.Where(item => item.PlanId == plan.PlanId).ToListAsync();
        Assert.Equal(PlanFeatureCatalog.All.Count, features.Count);
        Assert.True(features.Single(item => item.FeatureKey == "wallet").IsEnabled);
        Assert.All(features.Where(item => item.FeatureKey != "wallet"), item => Assert.False(item.IsEnabled));
        host.Audit.Verify(item => item.LogAsync("saas.plan.created",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Create_plan_rejects_invalid_payloads()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedPlanAsync(host, "TAKEN", "Taken", sortOrder: 0);
        host.SignInAsSuperAdmin();

        async Task<string> ErrorAsync(PlanBody body)
        {
            var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/plans", body);
            if (response.StatusCode == HttpStatusCode.Conflict) return "conflict";
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            return (await ReadJsonAsync(response)).GetProperty("error").GetString()!;
        }

        var valid = new PlanBody("VALID", "Valid plan", "EGP", 10m, 0m, 0m, 0m, 1, 1, 0, Array.Empty<object>());

        Assert.Equal("invalid_plan_code", await ErrorAsync(valid with { code = "x" }));
        Assert.Equal("invalid_plan_name", await ErrorAsync(valid with { name = "x" }));
        Assert.Equal("invalid_currency", await ErrorAsync(valid with { currencyCode = "EG" }));
        Assert.Equal("negative_price", await ErrorAsync(valid with { monthlyPrice = -1m }));
        Assert.Equal("annual_price_too_high", await ErrorAsync(valid with { monthlyPrice = 10m, annualPrice = 121m }));
        Assert.Equal("invalid_limits", await ErrorAsync(valid with { maxBuildings = 100001 }));
        Assert.Equal("unknown_feature", await ErrorAsync(valid with
        {
            features = new object[] { new { key = "not-a-feature", enabled = true, limit = 1 } }
        }));
        Assert.Equal("conflict", await ErrorAsync(valid with { code = "TAKEN" }));
    }

    [Fact]
    public async Task Toggle_plan_flips_active_state_and_audits()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await SeedPlanAsync(host, "TOGGLE", "Toggle", sortOrder: 0);
        Guid planId;
        await using (var db = host.NewDbContext())
            planId = (await db.SubscriptionPlans.SingleAsync()).PlanId;
        host.SignInAsSuperAdmin();

        var deactivate = await host.Client.PostAsync($"/api/v1/mobile/superadmin/plans/{planId:D}/toggle", null);
        var activate = await host.Client.PostAsync($"/api/v1/mobile/superadmin/plans/{planId:D}/toggle", null);
        var missing = await host.Client.PostAsync($"/api/v1/mobile/superadmin/plans/{Guid.NewGuid():D}/toggle", null);

        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.False((await ReadJsonAsync(deactivate)).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, activate.StatusCode);
        Assert.True((await ReadJsonAsync(activate)).GetProperty("isActive").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        host.Audit.Verify(item => item.LogAsync("saas.plan.deactivated",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
        host.Audit.Verify(item => item.LogAsync("saas.plan.activated",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Create_and_toggle_forbid_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignIn("admin");

        var create = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/plans", new { });
        var toggle = await host.Client.PostAsync($"/api/v1/mobile/superadmin/plans/{Guid.NewGuid():D}/toggle", null);

        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, toggle.StatusCode);
    }
}
