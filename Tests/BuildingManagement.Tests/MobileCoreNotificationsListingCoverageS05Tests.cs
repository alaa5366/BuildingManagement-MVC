using System.Net;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the mobile notification inbox listing endpoint of
/// MobileApiRegistration.Services1.cs: building/role guards, resident scoping,
/// admin permission checks, and the paged response with its unread count.
/// </summary>
public sealed class MobileCoreNotificationsListingCoverageS05Tests
{
    private static readonly byte AdminRecipient = 0;
    private static readonly byte ResidentRecipient = 1;

    [Fact]
    public async Task ListingNotifications_WithoutBuildingClaim_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Resident(buildingId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingNotifications_ForAnUnknownRole_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var user = MobileCoreHarnessCoverageS05.Principal("guest", Guid.NewGuid(), "guest@s05.test",
            MobileCoreHarnessCoverageS05.BuildingId, null, MobileCoreHarnessCoverageS05.SecurityStamp);

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications", user,
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingNotifications_ResidentWithoutApartment_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Resident(apartmentId: null),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingNotifications_ResidentWithStaleContext_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Resident(stamp: "stale"),
            query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ListingNotifications_ResidentGetsOwnPageAndUnreadCount()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            MobileCoreHarnessCoverageS05.AddNotification(db, ResidentRecipient,
                MobileCoreHarnessCoverageS05.ApartmentId, "announcement");
            MobileCoreHarnessCoverageS05.AddNotification(db, ResidentRecipient,
                MobileCoreHarnessCoverageS05.ApartmentId, "info", read: true);
            MobileCoreHarnessCoverageS05.AddNotification(db, ResidentRecipient,
                MobileCoreHarnessCoverageS05.SecondApartmentId, "info");
            MobileCoreHarnessCoverageS05.AddNotification(db, AdminRecipient, null, "info");
        });

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Resident(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(2, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("unreadCount").GetInt32());
        Assert.Equal(2, json.RootElement.GetProperty("totalItems").GetInt32());
    }

    [Fact]
    public async Task ListingNotifications_AdminWithoutDispatchPermission_CanReadOwnBuildingInbox()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "notification.dispatch")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task ListingNotifications_AdminGetsBuildingPage()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => MobileCoreHarnessCoverageS05.AddNotification(db, AdminRecipient, null));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Admin(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(1, json.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(1, json.RootElement.GetProperty("unreadCount").GetInt32());
    }


    [Fact]
    public async Task ListingNotifications_WithoutPlanFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "notifications")));

        var response = await harness.SendAsync("GET", "/api/v1/mobile/notifications",
            MobileCoreHarnessCoverageS05.Resident(), query: [new("page", "1"), new("pageSize", "20")]);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }
}
