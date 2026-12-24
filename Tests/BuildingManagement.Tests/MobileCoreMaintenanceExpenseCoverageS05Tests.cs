using System.Net;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Exercises the maintenance post-expense endpoint of MobileApiRegistration.Services1.cs:
/// the stacked feature/permission guards, amount validation, request-state conflicts,
/// category resolution, and the full ledger posting plus resident notification path.
/// </summary>
public sealed class MobileCoreMaintenanceExpenseCoverageS05Tests
{
    private static readonly string Route = "/api/v1/mobile/maintenance/{id}/post-expense";

    private static string SeedRequest(MobileCoreHarnessCoverageS05 harness, byte status = 0)
    {
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(
            db, status: status));
        return "mnt-" + requestId.ToString("N");
    }

    private static Task<MobileResponseCoverageS05> PostAsync(
        MobileCoreHarnessCoverageS05 harness, string id, decimal amount = 100m) =>
        harness.SendAsync("POST", Route, MobileCoreHarnessCoverageS05.Admin(),
            body: new { amount }, routeValues: new Dictionary<string, string?> { ["id"] = id });

    [Fact]
    public async Task PostingExpense_AsResident_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", Route,
            MobileCoreHarnessCoverageS05.Resident(), body: new { amount = 100m },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WithoutBuildingClaim_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await harness.SendAsync("POST", Route,
            MobileCoreHarnessCoverageS05.Admin(buildingId: null), body: new { amount = 100m },
            routeValues: new Dictionary<string, string?> { ["id"] = Guid.NewGuid().ToString("N") });

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WithoutExpensesFeature_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.PlanFeatures.RemoveRange(
            db.PlanFeatures.Where(item => item.FeatureKey == "expenses")));

        var response = await PostAsync(harness, Guid.NewGuid().ToString("N"));

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WithoutPostPermission_IsForbidden()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        harness.Mutate(db => db.RolePermissions.RemoveRange(
            db.RolePermissions.Where(item => item.PermissionKey == "expense.post")));

        var response = await PostAsync(harness, Guid.NewGuid().ToString("N"));

        Assert.Equal((int)HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WithInvalidAmount_IsRejected()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness);

        var zero = await PostAsync(harness, id, 0m);
        var negative = await PostAsync(harness, id, -5m);
        var imprecise = await PostAsync(harness, id, 10.999m);

        Assert.All(new[] { zero, negative, imprecise },
            response => Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode));
    }

    [Fact]
    public async Task PostingExpense_ForUnknownRequest_ReturnsNotFound()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();

        var response = await PostAsync(harness, Guid.NewGuid().ToString("N"));

        Assert.Equal((int)HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_ForCancelledRequest_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness, status: 3);

        var response = await PostAsync(harness, id);

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("maintenance_already_posted_or_cancelled", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostingExpense_ForAlreadyPostedRequest_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db =>
        {
            requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(db);
            MobileCoreHarnessCoverageS05.AddPostedExpenseTransaction(db, requestId);
        });

        var response = await PostAsync(harness, "mnt-" + requestId.ToString("N"));

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WithoutActiveCategory_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness);
        harness.Mutate(db => db.FinancialCategories.ToList()
            .ForEach(item => item.IsActive = false));

        var response = await PostAsync(harness, id);

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("no_active_expense_category", response.Body, StringComparison.Ordinal);
    }

    [Fact]
    public async Task PostingExpense_WhenFinancialPeriodIsClosed_Conflicts()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness);
        harness.Mutate(db => db.FinancialPeriods.ToList()
            .ForEach(item => item.Status = FinancialPeriodStatus.Closed));

        var response = await PostAsync(harness, id);

        Assert.Equal((int)HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("unavailable or closed", response.Body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task PostingExpense_WhenTitleExceedsLedgerNoteLimit_ReturnsBadRequest()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        Guid requestId = Guid.Empty;
        harness.Mutate(db => requestId = MobileCoreHarnessCoverageS05.AddMaintenanceRequest(
            db, title: new string('t', 600)));

        var response = await PostAsync(harness, "mnt-" + requestId.ToString("N"));

        Assert.Equal((int)HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PostingExpense_WhenResidentNotificationFails_StillPostsAndReturnsOk()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness);
        harness.Mutate(db => db.FinancialCategories.Add(new FinancialCategoryEntity
        {
            BuildingId = MobileCoreHarnessCoverageS05.BuildingId, Id = "cat-huge", Kind = "expense",
            Name = "صيانة " + new string('x', 4500), IsActive = true, SortOrder = 0
        }));

        var response = await PostAsync(harness, id);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        await using var db = harness.CreateDbContext();
        Assert.Empty(db.NotificationMessages.Where(item => item.Origin == "expense_new"));
        Assert.Single(await db.MaintenanceLedgerLinks.ToListAsync());
    }

    [Fact]
    public async Task PostingExpense_PostsToLedgerAndNotifiesResidents()
    {
        using var harness = MobileCoreHarnessCoverageS05.Create();
        var id = SeedRequest(harness);

        var response = await PostAsync(harness, id, 125.50m);

        Assert.Equal((int)HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(response.Body);
        Assert.Equal("expense", json.RootElement.GetProperty("kind").GetString());
        Assert.Equal("posted", json.RootElement.GetProperty("status").GetString());
        Assert.Equal(MobileCoreHarnessCoverageS05.CurrentMonthKey,
            json.RootElement.GetProperty("month").GetString());

        harness.Audit.Verify(logger => logger.LogAsync(
            "maintenance.posted_to_expenses",
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<object?>(), It.IsAny<string>()), Times.Once);

        await using var db = harness.CreateDbContext();
        var link = await db.MaintenanceLedgerLinks.SingleAsync();
        var record = await db.MaintenanceRequests.SingleAsync();
        Assert.Equal(record.RequestId, link.RequestId);
        var notices = await db.NotificationMessages
            .Where(item => item.Origin == "expense_new").ToListAsync();
        Assert.Equal(2, notices.Count);
    }
}
