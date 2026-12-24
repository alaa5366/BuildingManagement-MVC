using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using static BuildingManagement.Tests.MobileFinanceRequestsCoverageS02;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the mobile expense endpoints and the shared finance read guards:
/// authorized reads, malformed months, feature/permission denials, posting and reversal.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobileFinanceExpenseCoverageS02Tests
{
    [Fact]
    public async Task Expense_and_revenue_reads_return_the_current_month()
    {
        await using var host = await CreateAdminHostAsync();

        var expenses = await host.Client.GetAsync("/api/v1/mobile/finance/expenses");
        var revenues = await host.Client.GetAsync("/api/v1/mobile/finance/revenues?month=" + host.MonthKey);

        Assert.Equal(HttpStatusCode.OK, expenses.StatusCode);
        Assert.Equal(HttpStatusCode.OK, revenues.StatusCode);
        using var document = JsonDocument.Parse(await expenses.Content.ReadAsStringAsync());
        Assert.Equal(host.MonthKey, document.RootElement.GetProperty("month").GetString());
    }

    [Theory]
    [InlineData("/api/v1/mobile/finance/expenses?month=2026-13")]
    [InlineData("/api/v1/mobile/finance/revenues?month=bad")]
    public async Task Reads_reject_a_malformed_month(string url)
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync(url);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Finance_records_are_forbidden_for_residents()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("resident", FinanceMappings);

        var read = await host.Client.GetAsync("/api/v1/mobile/finance/expenses");
        var post = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 10m));

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, post.StatusCode);
    }

    [Fact]
    public async Task Finance_reads_are_forbidden_when_the_plan_lacks_the_feature()
    {
        await using var host = await CreateAdminHostAsync(db =>
        {
            foreach (var feature in db.PlanFeatures.Where(item => item.FeatureKey == "expenses").ToList())
                feature.IsEnabled = false;
        });

        var response = await host.Client.GetAsync("/api/v1/mobile/finance/expenses");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Finance_reads_are_forbidden_without_the_permission_grant()
    {
        await using var host = await CreateAdminHostAsync(db =>
            db.RolePermissions.RemoveRange(
                db.RolePermissions.Where(item => item.PermissionKey == "expense.read")));

        var response = await host.Client.GetAsync("/api/v1/mobile/finance/expenses");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Posting_an_expense_posts_a_ledger_transaction_and_appears_in_the_month()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "exp-1", "expense"));

        var posted = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 120.50m));
        var body = await posted.Content.ReadAsStringAsync();
        Assert.True(posted.StatusCode == HttpStatusCode.OK, body);
        Assert.Contains("\"status\":\"posted\"", body);

        await using var db = host.CreateDbContext();
        var transaction = await db.LedgerTransactions.SingleAsync();
        Assert.Equal(LedgerTransactionKind.Expense, transaction.Kind);
        Assert.Equal(LedgerTransactionStatus.Posted, transaction.Status);
        Assert.Equal(-120.50m, (await db.LedgerEntries.SingleAsync()).SignedAmount);
        Assert.Single(await db.FinancialAllocationBatches.ToListAsync());

        var read = await host.Client.GetAsync("/api/v1/mobile/finance/expenses?month=" + host.MonthKey);
        using var document = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal(1, document.RootElement.GetProperty("items").GetArrayLength());
        Assert.Equal(120.50m, document.RootElement.GetProperty("total").GetDecimal());
    }

    [Fact]
    public async Task Posting_an_expense_with_an_invalid_command_id_is_rejected()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 10m, commandId: "not-a-guid"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Posting_an_expense_with_invalid_finance_data_returns_a_validation_problem()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "exp-1", "expense"));

        var zeroAmount = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 0m));

        Assert.Equal(HttpStatusCode.BadRequest, zeroAmount.StatusCode);
        Assert.Contains("finance", await zeroAmount.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Posting_an_expense_for_a_missing_category_returns_conflict()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "missing-category", 10m));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reversing_a_posted_expense_creates_a_compensating_transaction()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "exp-1", "expense"));
        await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 90m));

        string sourceKey;
        await using (var db = host.CreateDbContext())
            sourceKey = (await db.LedgerTransactions.SingleAsync()).SourceKey!;

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/expenses/{sourceKey}/reverse",
            new { reason = "duplicate charge", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"status\":\"reversed\"", await response.Content.ReadAsStringAsync());
        await using var verify = host.CreateDbContext();
        Assert.Equal(2, await verify.LedgerTransactions.CountAsync());
        Assert.Contains(await verify.LedgerTransactions.ToListAsync(),
            item => item.Kind == LedgerTransactionKind.Reversal);
        Assert.Contains(await verify.AuditEvents.ToListAsync(), item => item.EventType == "ExpenseReversed");
    }

    [Fact]
    public async Task Reversing_a_posted_expense_by_its_ledger_transaction_id_is_idempotent_with_the_source_key()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "exp-1", "expense"));
        await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/expenses",
            CreateBody(host.MonthKey, "exp-1", 90m));

        string sourceKey;
        Guid ledgerTransactionId;
        await using (var db = host.CreateDbContext())
        {
            var transaction = await db.LedgerTransactions.SingleAsync();
            sourceKey = transaction.SourceKey!;
            ledgerTransactionId = transaction.LedgerTransactionId;
        }

        var bySourceKey = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/expenses/{sourceKey}/reverse",
            new { reason = "first reversal", commandId = Guid.NewGuid().ToString("D") });
        Assert.Equal(HttpStatusCode.OK, bySourceKey.StatusCode);

        // The ledger transaction id returned by the posting endpoint resolves to the same
        // original, so the second call returns the existing reversal instead of creating one.
        var byLedgerId = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/expenses/{ledgerTransactionId:D}/reverse",
            new { reason = "second reversal attempt", commandId = Guid.NewGuid().ToString("D") });
        Assert.Equal(HttpStatusCode.OK, byLedgerId.StatusCode);

        await using var verify = host.CreateDbContext();
        Assert.Equal(2, await verify.LedgerTransactions.CountAsync());
    }

    [Fact]
    public async Task Reversing_an_unknown_expense_returns_conflict()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/expenses/{Guid.NewGuid():D}/reverse",
            new { reason = "not found", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Theory]
    [InlineData("{ID}", " ", "{CMD}")]
    [InlineData("{ID}", "reason", "not-a-guid")]
    [InlineData(" ", "reason", "{CMD}")]
    public async Task Reversing_with_invalid_input_is_rejected(string id, string reason, string commandId)
    {
        await using var host = await CreateAdminHostAsync();
        var url = "/api/v1/mobile/finance/expenses/" +
            id.Replace("{ID}", Guid.NewGuid().ToString("D")) + "/reverse";

        var response = await host.Client.PostAsJsonAsync(url, new
        {
            reason,
            commandId = commandId.Replace("{CMD}", Guid.NewGuid().ToString("D"))
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reversing_an_expense_with_a_non_guid_id_returns_a_validation_problem()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/mobile/finance/expenses/not-a-guid/reverse",
            new { reason = "reason", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("finance", await response.Content.ReadAsStringAsync());
    }
}
