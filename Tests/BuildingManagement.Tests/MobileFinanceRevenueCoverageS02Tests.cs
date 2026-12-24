using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using static BuildingManagement.Tests.MobileFinanceRequestsCoverageS02;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the mobile revenue endpoints: posting through the ledger workflow,
/// read-back, reversal, conflicting reversal and validation failures.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobileFinanceRevenueCoverageS02Tests
{
    [Fact]
    public async Task Posting_a_revenue_uses_the_revenue_kind_and_can_be_read_back()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "rev-1", "revenue"));

        var posted = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/revenues",
            CreateBody(host.MonthKey, "rev-1", 75m, note: "Rent income"));
        Assert.Equal(HttpStatusCode.OK, posted.StatusCode);

        await using var db = host.CreateDbContext();
        var transaction = await db.LedgerTransactions.SingleAsync();
        Assert.Equal(LedgerTransactionKind.Revenue, transaction.Kind);
        Assert.Equal(75m, (await db.LedgerEntries.SingleAsync()).SignedAmount);

        var read = await host.Client.GetAsync("/api/v1/mobile/finance/revenues?month=" + host.MonthKey);
        using var document = JsonDocument.Parse(await read.Content.ReadAsStringAsync());
        Assert.Equal(1, document.RootElement.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Posting_a_revenue_with_invalid_data_returns_validation_or_conflict()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "rev-1", "revenue"));

        var invalidAmount = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/revenues",
            CreateBody(host.MonthKey, "rev-1", 0m));
        var missingCategory = await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/revenues",
            CreateBody(host.MonthKey, "missing", 10m));

        Assert.Equal(HttpStatusCode.BadRequest, invalidAmount.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, missingCategory.StatusCode);
    }

    [Fact]
    public async Task Reversing_a_posted_revenue_creates_a_compensating_transaction()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "rev-1", "revenue"));
        await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/revenues",
            CreateBody(host.MonthKey, "rev-1", 40m));

        string sourceKey;
        await using (var db = host.CreateDbContext())
            sourceKey = (await db.LedgerTransactions.SingleAsync()).SourceKey!;

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/revenues/{sourceKey}/reverse",
            new { reason = "mistake", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"kind\":\"revenue\"", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reversing_a_revenue_with_a_non_guid_id_returns_a_validation_problem()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/mobile/finance/revenues/not-a-guid/reverse",
            new { reason = "reason", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("finance", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Reversing_a_revenue_with_a_conflicting_reversal_returns_conflict()
    {
        await using var host = await CreateAdminHostAsync(db => SeedCategory(db, "rev-1", "revenue"));
        await host.Client.PostAsJsonAsync("/api/v1/mobile/finance/revenues",
            CreateBody(host.MonthKey, "rev-1", 30m));

        string sourceKey;
        await using (var db = host.CreateDbContext())
            sourceKey = (await db.LedgerTransactions.SingleAsync()).SourceKey!;
        await using (var db = host.CreateDbContext())
        {
            var now = DateTime.UtcNow;
            db.LedgerTransactions.Add(new LedgerTransactionEntity
            {
                LedgerTransactionId = Guid.NewGuid(), PeriodId = host.PeriodId,
                BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
                Kind = LedgerTransactionKind.Reversal, Status = LedgerTransactionStatus.Posted,
                IdempotencyKey = "finance:reverse:revenue:" + sourceKey,
                SourceType = "RevenueReversal", SourceKey = sourceKey,
                ReversesTransactionId = Guid.NewGuid(), CreatedAtUtc = now, PostedAtUtc = now
            });
            await db.SaveChangesAsync();
        }

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/revenues/{sourceKey}/reverse",
            new { reason = "conflict", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
