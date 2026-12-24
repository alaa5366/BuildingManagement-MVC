using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S04 guard coverage for the mobile building-management segment: every mapped endpoint
/// rejects anonymous callers with 401, rejects impersonated admins with 403, and the
/// per-endpoint plan-feature checks fail closed independently of each other.
/// </summary>
public sealed class MobileBuildingManagementGuardsCoverageS04Tests
{
    private static Dictionary<string, string> Route(string key, string value) => new() { [key] = value };

    private static readonly Dictionary<string, string> ApartmentRoute =
        Route("apartmentId", MobileBuildingManagementHarnessCoverageS04.ApartmentId);

    private static readonly Dictionary<string, string> FloorRoute =
        Route("floorId", MobileBuildingManagementHarnessCoverageS04.FloorId);

    private static readonly Dictionary<string, string> ResidentRoute =
        Route("id", Guid.Parse("44444444-4444-4444-4444-444444444444").ToString("D"));

    private static readonly (string Method, string RoutePattern, object? Body,
        Dictionary<string, string>? RouteValues)[] Endpoints =
    [
        ("PATCH", "/api/v1/mobile/building-management/apartments/{apartmentId}/status",
            new { action = "open", reason = "guard" }, ApartmentRoute),
        ("PUT", "/api/v1/mobile/building-management/apartments/{apartmentId}",
            new { owner = "Owner", label = "L", monthlyFee = 1m, notes = "", email = "" }, ApartmentRoute),
        ("GET", "/api/v1/mobile/building-management", null, null),
        ("POST", "/api/v1/mobile/building-management/floors", new { label = "Guard floor" }, null),
        ("DELETE", "/api/v1/mobile/building-management/apartments/{apartmentId}", null, ApartmentRoute),
        ("POST", "/api/v1/mobile/building-management/apartments/{apartmentId}/restore", null, ApartmentRoute),
        ("DELETE", "/api/v1/mobile/building-management/floors/{floorId}", null, FloorRoute),
        ("POST", "/api/v1/mobile/building-management/floors/{floorId}/restore", null, FloorRoute),
        ("GET", "/api/v1/mobile/admin/residents", null, null),
        ("POST", "/api/v1/mobile/admin/residents", new
        {
            apartmentId = MobileBuildingManagementHarnessCoverageS04.ApartmentId,
            name = "Guard resident", phone = "01000000001", isPrimary = false, isOwner = false
        }, null),
        ("PUT", "/api/v1/mobile/admin/residents/{id}",
            new { name = "Guard resident", phone = "01000000001", isPrimary = false, isOwner = false },
            ResidentRoute),
        ("POST", "/api/v1/mobile/admin/residents/{id}/move",
            new { targetApartmentId = MobileBuildingManagementHarnessCoverageS04.TargetApartmentId },
            ResidentRoute),
        ("PATCH", "/api/v1/mobile/admin/residents/{id}/status",
            new { action = "disable", reason = "guard" }, ResidentRoute)
    ];

    [Fact]
    public async Task Every_segment_endpoint_rejects_anonymous_requests()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var anonymous = MobileBuildingManagementHarnessCoverageS04.CreatePrincipal(authenticated: false);

        foreach (var (method, route, body, routeValues) in Endpoints)
        {
            var response = await harness.InvokeAsync(method, route, body, anonymous, routeValues);
            Assert.True(response.Status == 401, $"{method} {route} returned {response.Status}: {response.Body}");
        }
    }

    [Fact]
    public async Task Every_segment_endpoint_rejects_impersonated_admins()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        var impersonated = MobileBuildingManagementHarnessCoverageS04.CreatePrincipal(impersonated: true);
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        var failures = new List<string>();

        foreach (var (method, route, body, routeValues) in Endpoints)
        {
            var response = await harness.InvokeAsync(method, route, body, impersonated, routeValues);
            if (response.Status != 403)
                failures.Add($"{method} {route} returned {response.Status}: {response.Body}");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [Fact]
    public async Task Plan_feature_checks_fail_closed_per_endpoint()
    {
        await using var harness = await MobileBuildingManagementHarnessCoverageS04.CreateAsync();
        harness.BuildingStore.Building = MobileBuildingSeedCoverageS04.CreateDefault();
        await using (var db = harness.DbFactory.CreateDbContext())
        {
            var feature = await db.PlanFeatures.SingleAsync(item => item.FeatureKey == "building_management");
            feature.IsEnabled = false;
            await db.SaveChangesAsync();
        }

        var buildingRead = await harness.InvokeAsync("GET", "/api/v1/mobile/building-management");
        var residentRead = await harness.InvokeAsync("GET", "/api/v1/mobile/admin/residents");

        Assert.Equal(403, buildingRead.Status);
        Assert.Equal(200, residentRead.Status);
    }
}
