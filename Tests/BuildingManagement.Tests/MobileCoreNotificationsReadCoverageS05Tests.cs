using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the single-notification and mark-all-read endpoints of
/// MobileApiRegistration.Services1.cs: role/context guards, unknown ids,
/// successful read-state writes, and the marked-count response.
/// </summary>
public sealed class MobileCoreNotificationsReadCoverageS05Tests
{
    private static readonly byte AdminRecipient = 0;

    [Fact]
    public async Task MarkingNotificationRead_WithoutBuildingClaim_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Resident(buildingId: null),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MarkingNotificationRead_ResidentMissingApartment_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Resident(apartmentId: null),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MarkingNotificationRead_ForUnknownRole_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var user = MobileCoreHarnessCoverageS05.Principal("guest", Guid.NewGuid(), "guest@s05.test",
            MobileCoreHarnessCoverageS05.BuildingId, null, MobileCoreHarnessCoverageS05.SecurityStamp);

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read", user,
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task MarkingNotificationRead_UnknownNotification_ReturnsNotFound()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Resident(),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task MarkingNotificationRead_ResidentMarksOwnNotification()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid messageId = Guid.Empty;
        harness.Mutate(db => messageId = MobileCoreHarnessCoverageS05.AddNotification(db));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Resident(),
            routeValues: new Dictionary<string, string?> { ["id"] = messageId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.NoContent, response.StatusCode);
        await using var db = harness.CreateDbContext();
        Assert.NotNull((await db.NotificationReadStates.SingleAsync()).ReadAtUtc);
    }

    [Fact]
    public async Task MarkingNotificationRead_AdminWithoutDispatchPermission_IsAllowedForOwnInbox()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid messageId = Guid.Empty;
        harness.Mutate(db =>
        {
            db.RolePermissions.RemoveRange(db.RolePermissions.Where(item => item.PermissionKey == "notification.dispatch"));
            messageId = MobileCoreHarnessCoverageS05.AddNotification(db, AdminRecipient, null);
        });

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = messageId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task MarkingNotificationRead_AdminMarksAdminNotification()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid messageId = Guid.Empty;
        harness.Mutate(db => messageId = MobileCoreHarnessCoverageS05.AddNotification(
            db, AdminRecipient, null));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = messageId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.NoContent, response.StatusCode);
    }

    [Fact]
    public async Task ReadAll_ForUnknownRole_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var user = MobileCoreHarnessCoverageS05.Principal("guest", Guid.NewGuid(), "guest@s05.test",
            MobileCoreHarnessCoverageS05.BuildingId, null, MobileCoreHarnessCoverageS05.SecurityStamp);

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/read-all", user);

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task ReadAll_ResidentMarksUnreadNotificationsAndReturnsCount()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db =>
        {
            MobileCoreHarnessCoverageS05.AddNotification(db);
            MobileCoreHarnessCoverageS05.AddNotification(db);
            MobileCoreHarnessCoverageS05.AddNotification(db, read: true);
        });

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/read-all",
            MobileCoreHarnessCoverageS05.Resident());

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(2, json.RootElement.GetProperty("markedCount").GetInt32());
    }

    [Fact]
    public async Task ReadAll_AdminWithoutDispatchPermission_IsAllowedForOwnInbox()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "notification.dispatch")));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/notifications/read-all",
            MobileCoreHarnessCoverageS05.Admin());

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
    }


    [Fact]
    public async Task ReadEndpoints_WithoutPlanFeature_AreForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "notifications")));

        var single = await harness.SendAsync("POST", "/api/v1/mobile/notifications/{id}/read",
            MobileCoreHarnessCoverageS05.Resident(),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });
        var all = await harness.SendAsync("POST", "/api/v1/mobile/notifications/read-all",
            MobileCoreHarnessCoverageS05.Resident());

        Assert.Equal((int)HttpStatusCode.Forbidden, single.StatusCode);
        Assert.Equal((int)HttpStatusCode.Forbidden, all.StatusCode);
    }
}
