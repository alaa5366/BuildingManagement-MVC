using System.Net;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the maintenance status and delete endpoints of
/// MobileApiRegistration.Services1.cs: admin guards, payload validation, status updates,
/// posted-ledger and attachment conflicts, and successful deletion.
/// </summary>
public sealed class MobileCoreMaintenanceAdminCoverageS05Tests
{
    private static readonly string StatusRoute = "/api/v1/mobile/maintenance/{id}/status";
    private static readonly string ItemRoute = "/api/v1/mobile/maintenance/{id}";

    [Fact]
    public async Task UpdatingMaintenanceStatus_AsResident_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Resident(), body: new { status = "done" },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_WithoutManagePermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "maintenance.manage")));

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "done" },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_WithoutFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "maintenance")));

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "done" },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_WithInvalidPayload_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db));
        var route = new Dictionary<string, string?> { ["id"] = requestId.ToString("N") };

        var empty = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "" }, routeValues: route);
        var tooLong = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = new string('s', 33) }, routeValues: route);
        var reasonTooLong = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { status = "done", reason = new string('r', 501) }, routeValues: route);

        Assert.All(new[] { empty, tooLong, reasonTooLong },
            response => Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_ForUnknownRequest_ReturnsNotFound()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "done" },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_UpdatesStatusAndRecordsReason()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db));

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { status = "done", reason = "Fixed" },
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal("done", json.RootElement.GetProperty("status").GetString());
        await using var db = harness.CreateDbContext();
        var saved = await db.MaintenanceRequests.Include(item => item.StatusEvents).SingleAsync();
        Assert.Equal((byte)2, saved.Status);
        Assert.Contains(saved.StatusEvents, item => item.Reason == "Fixed");
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_ForUnsupportedStatus_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db));

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "bogus" },
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("status", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UpdatingMaintenanceStatus_WithPostedLedgerLink_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db =>
        {
            requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db);
            MobileCoreHarnessCoverageS05.AddPostedExpenseTransaction(db, requestId);
        });

        var response = await harness.SendAsync("PATCH", StatusRoute,
            MobileCoreHarnessCoverageS05.Admin(), body: new { status = "done" },
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task DeletingMaintenance_AsResident_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Resident(),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeletingMaintenance_WithoutManagePermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "maintenance.manage")));

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task DeletingMaintenance_WithOverlongId_IsBadRequest()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = new string('x', 81) });

        Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task DeletingMaintenance_ForUnknownRequest_ReturnsNotFound()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task DeletingMaintenance_RemovesRequest()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db));

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.True(json.RootElement.GetProperty("deleted").GetBoolean());
        await using var db = harness.CreateDbContext();
        Assert.Empty(db.MaintenanceRequests);
    }

    [Fact]
    public async Task DeletingMaintenance_WithAttachment_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db =>
        {
            requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db);
            db.MaintenanceAttachments.Add(new MaintenanceAttachmentEntity
            {
                AttachmentId = Guid.NewGuid(),
                RequestId = requestId,
                StorageKey = "key",
                FileName = "photo.jpg",
                SizeBytes = 10,
                UploadedAtUtc = DateTime.UtcNow
            });
        });

        var response = await harness.SendAsync("DELETE", ItemRoute,
            MobileCoreHarnessCoverageS05.Admin(),
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task CreatingMaintenanceRecord_AsAdmin_PersistsBuildingScopedRecord()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance/records",
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { title = "Elevator inspection", description = "Quarterly check",
                date = "2026-12-29", vendor = "Lift Co", status = "open" });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        await using var db = harness.CreateDbContext();
        var saved = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal("Elevator inspection", saved.Title);
        Assert.Equal("Quarterly check", saved.Description);
        Assert.Equal("bld-s05", saved.BuildingId);
    }

    [Fact]
    public async Task CreatingMaintenanceRecord_AsResident_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance/records",
            MobileCoreHarnessCoverageS05.Resident(),
            body: new { title = "Not allowed", date = "2026-12-29", status = "open" });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task CreatingMaintenanceRecord_WithInvalidDate_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", "/api/v1/mobile/maintenance/records",
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { title = "Invalid date", date = "29/12/2026", status = "open" });

        Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task UpdatingMaintenanceRecord_AsAdmin_PersistsMetadata()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db));

        var response = await harness.SendAsync("PUT", "/api/v1/mobile/maintenance/{id}/record",
            MobileCoreHarnessCoverageS05.Admin(),
            body: new { title = "Updated title", description = "Updated description",
                date = "2026-12-28", vendor = "Updated vendor", status = "inprogress" },
            routeValues: new Dictionary<string, string?> { ["id"] = requestId.ToString("N") });

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        await using var db = harness.CreateDbContext();
        var saved = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal("Updated title", saved.Title);
        Assert.Equal("Updated description", saved.Description);
    }
}
