using System.Net;
using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the mobile financial report endpoints: JSON report building,
/// range validation, impersonation guards and CSV export with formula escaping.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobileFinanceReportsCoverageS02Tests
{
    private static readonly string[] FinanceMappings = ["MapFinanceEndpoints23"];

    private static Task<MobileFinanceTestHostCoverageS02> CreateAdminHostAsync(
        Action<AppDbContext>? seed = null,
        Action<TestIdentityCoverageS02>? customizeClaims = null) =>
        MobileFinanceTestHostCoverageS02.CreateAsync(
            "admin", FinanceMappings, seed: seed, customizeClaims: customizeClaims);

    [Fact]
    public async Task Financial_report_returns_the_building_summary_for_the_default_range()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(MobileFinanceTestHostCoverageS02.BuildingId,
            root.GetProperty("building").GetProperty("id").GetString());
        Assert.Equal("6m", root.GetProperty("range").GetString());
        Assert.Equal(6, root.GetProperty("monthly").GetArrayLength());
        Assert.Equal(1, root.GetProperty("wallets").GetArrayLength());
    }

    [Theory]
    [InlineData("year")]
    [InlineData("all")]
    [InlineData("12m")]
    public async Task Financial_report_accepts_every_supported_range(string range)
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial?range=" + range);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(range, document.RootElement.GetProperty("range").GetString());
    }

    [Fact]
    public async Task Financial_report_rejects_an_unknown_range()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial?range=99m");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Financial_report_is_forbidden_for_impersonated_admins()
    {
        await using var host = await CreateAdminHostAsync(customizeClaims: identity =>
            identity.Claims.Add(new Claim("impersonated", "true")));

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Csv_export_returns_a_file_and_writes_audit()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial/export.csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("Range", text);
        Assert.Contains("Net balance", text);
        Assert.Contains(host.Audit.Calls, call => call.Action == "report_export");
    }

    [Fact]
    public async Task Csv_export_neutralizes_spreadsheet_formulas()
    {
        await using var host = await CreateAdminHostAsync(db =>
        {
            var building = db.Buildings.Single(item => item.Id == MobileFinanceTestHostCoverageS02.BuildingId);
            building.Name = "=SUM(A1)";
        });

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial/export.csv");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("'=SUM(A1)", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Csv_export_rejects_an_unknown_range()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial/export.csv?range=nope");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Report_endpoints_are_forbidden_without_the_permission_grant()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("admin", FinanceMappings,
            seed: db => db.RolePermissions.RemoveRange(
                db.RolePermissions.Where(item => item.PermissionKey == "reports.view")));

        var report = await host.Client.GetAsync("/api/v1/mobile/reports/financial");
        var export = await host.Client.GetAsync("/api/v1/mobile/reports/financial/export.csv");

        Assert.Equal(HttpStatusCode.Forbidden, report.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, export.StatusCode);
    }

    [Fact]
    public async Task Financial_report_summarizes_categories_debtors_and_creditors()
    {
        await using var host = await CreateAdminHostAsync(db =>
        {
            var periodId = db.FinancialPeriods.Single().PeriodId;
            var now = DateTime.UtcNow;
            var expenseId = Guid.NewGuid();
            var depositId = Guid.NewGuid();
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
                Id = "a2", FloorId = "f1", Number = 2, Label = "Apt 2"
            });
            db.FinancialCategories.Add(new FinancialCategoryEntity
            {
                BuildingId = MobileFinanceTestHostCoverageS02.BuildingId, Id = "exp-1",
                Kind = "expense", Name = "Utilities", IsActive = true, SortOrder = 1
            });
            db.LedgerTransactions.AddRange(
                new LedgerTransactionEntity
                {
                    LedgerTransactionId = expenseId, PeriodId = periodId,
                    BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
                    Kind = LedgerTransactionKind.Expense, Status = LedgerTransactionStatus.Posted,
                    IdempotencyKey = "expense-1", SourceSystem = "application",
                    SourceType = "Expense", SourceKey = "src-exp",
                    CreatedAtUtc = now, PostedAtUtc = now
                },
                new LedgerTransactionEntity
                {
                    LedgerTransactionId = depositId, PeriodId = periodId,
                    BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
                    Kind = LedgerTransactionKind.Deposit, Status = LedgerTransactionStatus.Posted,
                    IdempotencyKey = "deposit-1", SourceSystem = "application",
                    SourceType = "PaymentDeposit", SourceKey = "src-dep",
                    CreatedAtUtc = now, PostedAtUtc = now
                });
            db.LedgerEntries.AddRange(
                LedgerEntry(expenseId, periodId, "a1", LedgerEntryKind.ExpenseAllocation, -60m, now),
                LedgerEntry(expenseId, periodId, "a2", LedgerEntryKind.ExpenseAllocation, -40m, now),
                LedgerEntry(depositId, periodId, "a1", LedgerEntryKind.Deposit, 150m, now));
            db.AuditEvents.Add(new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(), OccurredAtUtc = now,
                BuildingId = MobileFinanceTestHostCoverageS02.BuildingId, EventCategory = "Finance",
                EventType = "ExpensePosted", ResourceType = "Expense", ResourceReference = "src-exp",
                Outcome = 0, SafeDetailsJson = "{\"categoryId\":\"exp-1\"}"
            });
        });

        var response = await host.Client.GetAsync("/api/v1/mobile/reports/financial");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var root = document.RootElement;
        Assert.Equal(1, root.GetProperty("expenseCategories").GetArrayLength());
        Assert.Equal(100m, root.GetProperty("expenseCategories")[0].GetProperty("total").GetDecimal());
        Assert.Equal(1, root.GetProperty("debtors").GetArrayLength());
        Assert.Equal(1, root.GetProperty("creditors").GetArrayLength());
        Assert.True(root.GetProperty("summary").GetProperty("expenses").GetDecimal() > 0m);
    }

    private static LedgerEntryEntity LedgerEntry(
        Guid transactionId, Guid periodId, string apartmentId, LedgerEntryKind kind,
        decimal amount, DateTime now) => new()
    {
        LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId, PeriodId = periodId,
        BuildingId = MobileFinanceTestHostCoverageS02.BuildingId, ApartmentId = apartmentId,
        EntryKind = kind, SignedAmount = amount, CurrencyCode = "EGP",
        EffectiveAtUtc = now, CreatedAtUtc = now
    };
}
