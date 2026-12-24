using System.Net;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the announcement inbox endpoint of MobileApiRegistration.Services1.cs: the
/// authorization/feature guards, announcement-only filtering, and the paging clamp math
/// for residents and admins.
/// </summary>
public sealed class MobileCoreAnnouncementsInboxCoverageS05Tests
{
    [Fact]
    public async Task ListingAnnouncements_WithInvalidContext_ReturnsUnauthorized()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(stamp: "stale"),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_WithoutBuildingClaim_IsUnauthorized()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(buildingId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_ResidentWithoutApartment_IsUnauthorized()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(apartmentId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_ResidentWithoutNotificationsFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "notifications")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_ResidentGetsOnlyAnnouncementsWithClampedPaging()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            for (var index = 1; index <= 3; index++)
                MobileCoreHarnessCoverageS05.AddNotification(db, origin: "announcement",
                    read: index == 3, createdAt: new DateTime(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc).AddMinutes(index));
            MobileCoreHarnessCoverageS05.AddNotification(db, origin: "info");
        });

        var defaults = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(), query: [new("page", "0"), new("pageSize", "0")]);
        Assert.Equal((int)HttpStatusCode.OK, defaults.StatusCode);
        using (var json = JsonDocument.Parse(defaults.Body))
        {
            Assert.Equal(3, json.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(1, json.RootElement.GetProperty("currentPage").GetInt32());
            Assert.Equal(20, json.RootElement.GetProperty("pageSize").GetInt32());
            Assert.Equal(3, json.RootElement.GetProperty("totalItems").GetInt32());
            Assert.Equal(1, json.RootElement.GetProperty("totalPages").GetInt32());
            Assert.Equal(2, json.RootElement.GetProperty("unreadCount").GetInt32());
        }

        var clamped = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(), query: [new("page", "99"), new("pageSize", "2")]);
        using (var json = JsonDocument.Parse(clamped.Body))
        {
            Assert.Equal(1, json.RootElement.GetProperty("items").GetArrayLength());
            Assert.Equal(2, json.RootElement.GetProperty("currentPage").GetInt32());
            Assert.Equal(2, json.RootElement.GetProperty("pageSize").GetInt32());
            Assert.Equal(2, json.RootElement.GetProperty("totalPages").GetInt32());
        }

        var capped = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(), query: [new("page", "1"), new("pageSize", "500")]);
        using var cappedJson = JsonDocument.Parse(capped.Body);
        Assert.Equal(50, cappedJson.RootElement.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task ListingAnnouncements_AdminWithoutDispatchPermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "notification.dispatch")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_AdminWithoutNotificationsFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "notifications")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingAnnouncements_AdminGetsBuildingPage()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            MobileCoreHarnessCoverageS05.AddNotification(db, recipientType: 0, apartmentId: null,
                origin: "announcement");
            MobileCoreHarnessCoverageS05.AddNotification(db, recipientType: 0, apartmentId: null);
        });

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(1, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task ListingAnnouncements_ForAnUnknownRole_IsUnauthorized()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var user = MobileCoreHarnessCoverageS05.Principal("guest", Guid.NewGuid(), "guest@s05.test",
            MobileCoreHarnessCoverageS05.BuildingId, null, MobileCoreHarnessCoverageS05.SecurityStamp);

        var response = await harness.SendAsync("GET", "/api/v1/mobile/announcements", user,
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
