using System.Net;
using System.Net.Http.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the mobile deposit workflow endpoints: cancellation, reversal and
/// confirmation including their not-found, validation and conflict outcomes.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobileWalletDepositsCoverageS02Tests
{
    private static readonly string[] WalletMappings = ["MapWalletEndpoints22"];

    private static Task<MobileFinanceTestHostCoverageS02> CreateAdminHostAsync(
        Action<AppDbContext>? seed = null) =>
        MobileFinanceTestHostCoverageS02.CreateAsync("admin", WalletMappings, seed: seed);

    private static PaymentDepositEntity PendingDeposit(AppDbContext db, Guid id) => new()
    {
        PaymentDepositId = id, PeriodId = db.FinancialPeriods.Single().PeriodId,
        BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
        ApartmentId = MobileFinanceTestHostCoverageS02.ApartmentId,
        Amount = 50m, CurrencyCode = "EGP", Status = PaymentDepositStatus.Pending,
        SubmittedAtUtc = DateTime.UtcNow, SourceSystem = "application"
    };

    private static void SeedConfirmedDeposit(
        AppDbContext db, Guid depositId, Guid transactionId, decimal amount)
    {
        var now = DateTime.UtcNow;
        var periodId = db.FinancialPeriods.Single().PeriodId;
        db.PaymentDeposits.Add(new PaymentDepositEntity
        {
            PaymentDepositId = depositId, PeriodId = periodId,
            BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
            ApartmentId = MobileFinanceTestHostCoverageS02.ApartmentId,
            Amount = amount, CurrencyCode = "EGP", Status = PaymentDepositStatus.Confirmed,
            SubmittedAtUtc = now, ConfirmedAtUtc = now, PostedTransactionId = transactionId,
            SourceSystem = "application"
        });
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = transactionId, PeriodId = periodId,
            BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
            Kind = LedgerTransactionKind.Deposit, Status = LedgerTransactionStatus.Posted,
            IdempotencyKey = "deposit-" + transactionId.ToString("N"),
            SourceSystem = "application", SourceType = "PaymentDeposit",
            SourceKey = depositId.ToString("D"), CreatedAtUtc = now, PostedAtUtc = now
        });
        db.LedgerEntries.Add(new LedgerEntryEntity
        {
            LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId,
            PeriodId = periodId, BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
            ApartmentId = MobileFinanceTestHostCoverageS02.ApartmentId,
            EntryKind = LedgerEntryKind.Deposit, SignedAmount = amount, CurrencyCode = "EGP",
            EffectiveAtUtc = now, CreatedAtUtc = now
        });
    }

    [Fact]
    public async Task Cancelling_a_pending_deposit_marks_it_cancelled()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db => db.PaymentDeposits.Add(PendingDeposit(db, depositId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/cancel", new { reason = "duplicate receipt" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"cancelled\"", await response.Content.ReadAsStringAsync());
        await using var verify = host.CreateDbContext();
        Assert.Equal(PaymentDepositStatus.Cancelled, (await verify.PaymentDeposits.SingleAsync()).Status);
    }

    [Fact]
    public async Task Cancelling_an_unknown_deposit_returns_not_found()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{Guid.NewGuid():D}/cancel", new { reason = "duplicate" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Cancelling_without_a_reason_is_rejected()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db => db.PaymentDeposits.Add(PendingDeposit(db, depositId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/cancel", new { reason = "  " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Cancelling_a_confirmed_deposit_returns_conflict()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db =>
            SeedConfirmedDeposit(db, depositId, Guid.NewGuid(), 50m));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/cancel", new { reason = "too late" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reversing_a_confirmed_deposit_creates_a_reversal()
    {
        var depositId = Guid.NewGuid();
        var transactionId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db =>
            SeedConfirmedDeposit(db, depositId, transactionId, 50m));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/reverse", new { reason = "bank returned" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"reversed\"", await response.Content.ReadAsStringAsync());
        await using var verify = host.CreateDbContext();
        var deposit = await verify.PaymentDeposits.SingleAsync();
        Assert.Equal(PaymentDepositStatus.Reversed, deposit.Status);
        Assert.NotNull(deposit.ReversalTransactionId);
        Assert.Contains(await verify.LedgerTransactions.ToListAsync(),
            item => item.Kind == LedgerTransactionKind.Reversal);
    }

    [Fact]
    public async Task Reversing_a_pending_deposit_returns_conflict()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db => db.PaymentDeposits.Add(PendingDeposit(db, depositId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/reverse", new { reason = "not confirmed" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reversing_an_unknown_deposit_returns_not_found()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{Guid.NewGuid():D}/reverse", new { reason = "unknown" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Confirming_a_pending_deposit_posts_one_ledger_transaction()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db => db.PaymentDeposits.Add(PendingDeposit(db, depositId)));

        var response = await host.Client.PostAsync($"/api/v1/mobile/deposits/{depositId:D}/confirm", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"confirmed\"", await response.Content.ReadAsStringAsync());
        await using var verify = host.CreateDbContext();
        Assert.Equal(PaymentDepositStatus.Confirmed, (await verify.PaymentDeposits.SingleAsync()).Status);
        Assert.Equal(LedgerTransactionKind.Deposit, (await verify.LedgerTransactions.SingleAsync()).Kind);
    }

    [Fact]
    public async Task Confirming_an_unknown_deposit_returns_not_found()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsync($"/api/v1/mobile/deposits/{Guid.NewGuid():D}/confirm", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Confirming_a_cancelled_deposit_returns_conflict()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db =>
        {
            var deposit = PendingDeposit(db, depositId);
            deposit.Status = PaymentDepositStatus.Cancelled;
            db.PaymentDeposits.Add(deposit);
        });

        var response = await host.Client.PostAsync($"/api/v1/mobile/deposits/{depositId:D}/confirm", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Deposit_admin_endpoints_are_forbidden_for_residents()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("resident", WalletMappings);
        var id = Guid.NewGuid();

        var cancel = await host.Client.PostAsJsonAsync($"/api/v1/mobile/deposits/{id:D}/cancel", new { reason = "x" });
        var reverse = await host.Client.PostAsJsonAsync($"/api/v1/mobile/deposits/{id:D}/reverse", new { reason = "x" });
        var confirm = await host.Client.PostAsync($"/api/v1/mobile/deposits/{id:D}/confirm", null);

        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reverse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirm.StatusCode);
    }

    [Fact]
    public async Task Deposit_admin_endpoints_are_forbidden_when_the_plan_lacks_the_wallet_feature()
    {
        await using var host = await CreateAdminHostAsync(db =>
        {
            foreach (var feature in db.PlanFeatures.Where(item => item.FeatureKey == "wallet").ToList())
                feature.IsEnabled = false;
        });
        var id = Guid.NewGuid();

        var cancel = await host.Client.PostAsJsonAsync($"/api/v1/mobile/deposits/{id:D}/cancel", new { reason = "x" });
        var reverse = await host.Client.PostAsJsonAsync($"/api/v1/mobile/deposits/{id:D}/reverse", new { reason = "x" });
        var confirm = await host.Client.PostAsync($"/api/v1/mobile/deposits/{id:D}/confirm", null);

        Assert.Equal(HttpStatusCode.Forbidden, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, reverse.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, confirm.StatusCode);
    }

    [Fact]
    public async Task Reversing_without_a_reason_is_rejected()
    {
        var depositId = Guid.NewGuid();
        await using var host = await CreateAdminHostAsync(db => db.PaymentDeposits.Add(PendingDeposit(db, depositId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{depositId:D}/reverse", new { reason = " " });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
