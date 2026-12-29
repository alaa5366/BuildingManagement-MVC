using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the announcement publish endpoint of MobileApiRegistration.Services1.cs:
/// the admin-only guard, payload validation, the successful fan-out to active apartments,
/// and the conflict when no apartment can receive it.
/// </summary>
public sealed class MobileCoreAnnouncementsCreateCoverageS05Tests
{
    [Fact]
    public async Task CreatingAnnouncement_AsResident_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Resident(), body: new { title = "Title", body = "Body" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreatingAnnouncement_WithoutNotificationsFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "notifications")));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title = "Title", body = "Body" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreatingAnnouncement_WithoutPermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "notification.dispatch")));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title = "Title", body = "Body" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Theory]
    [InlineData("", "Body")]
    [InlineData("Title", "")]
    [InlineData("   ", "Body")]
    public async Task CreatingAnnouncement_WithInvalidPayload_IsRejected(string title, string body)
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title, body });

        Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("announcement", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreatingAnnouncement_WithTooLongTitleOrBody_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var longTitle = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { title = new string('x', 251), body = "Body" });
        var longBody = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { title = "Title", body = new string('y', 4001) });

        Assert.Equal((int)HttpStatusCode.BadRequest, longTitle.StatusCode);
        Assert.Equal((int)HttpStatusCode.BadRequest, longBody.StatusCode);
    }

    [Fact]
    public async Task CreatingAnnouncement_PublishesToEveryActiveApartment()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title = "Water outage", body = "Tomorrow 9-12." });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal(2, json.RootElement.GetProperty("recipientCount").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(json.RootElement.GetProperty("id").GetString()));
        await using var db = harness.CreateDbContext();
        var message = await db.NotificationMessages.Include(item => item.Recipients)
            .SingleAsync(item => item.Origin == "announcement");
        Assert.Equal(2, message.Recipients.Count);
        Assert.All(message.Recipients, recipient => Assert.True(
            recipient.ApartmentId is MobileCoreHarnessCoverageS05.ApartmentId
                or MobileCoreHarnessCoverageS05.SecondApartmentId));
    }

    [Fact]
    public async Task CreatingAnnouncement_WithoutActiveApartments_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.Apartments.ToList().ForEach(item => item.IsClosed = true));

        var response = await harness.SendAsync("POST", "/api/v1/mobile/announcements",
            MobileCoreHarnessCoverageS05.Admin(), body: new { title = "Title", body = "Body" });

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("no active apartments", response.Body, StringComparison.OrdinalIgnoreCase);
    }
}
