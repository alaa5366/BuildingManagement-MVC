using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for the resident/admin wallet summary endpoint
/// (MobileApiRegistration.Wallet1.cs): scope guards, month and filter validation,
/// pagination clamping, and the resident/admin response projections.
/// </summary>
public sealed class MobileWalletCoverageS03Tests
{
    private const string WalletRoute = "GET /api/v1/mobile/wallet";

    [Fact]
    public async Task Wallet_without_a_building_claim_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident(buildingId: null));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Wallet_is_forbidden_when_the_tenant_plan_lacks_the_wallet_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync();
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Resident_without_an_apartment_claim_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident(apartmentId: null));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("?fromMonth=2026-13")]
    [InlineData("?toMonth=not-a-month")]
    [InlineData("?fromMonth=2026-12&toMonth=2026-01")]
    public async Task Resident_with_an_invalid_month_range_gets_a_validation_problem(string query)
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.Query(http, query.TrimStart('?')));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("month", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Theory]
    [InlineData("?type=refund")]
    [InlineData("?status=unknown")]
    public async Task Resident_with_an_unsupported_filter_gets_a_validation_problem(string query)
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.Query(http, query.TrimStart('?')));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("filter", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Resident_wallet_returns_the_balance_and_clamped_paging()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await database.AddDepositAsync();
        await using (var db = database.CreateDbContext())
        {
            var period = await db.FinancialPeriods.SingleAsync();
            var transaction = new LedgerTransactionEntity
            {
                LedgerTransactionId = Guid.NewGuid(), PeriodId = period.PeriodId, BuildingId = "B1",
                Kind = LedgerTransactionKind.Deposit, Status = LedgerTransactionStatus.Posted,
                IdempotencyKey = "s03-deposit", CreatedAtUtc = DateTime.UtcNow, PostedAtUtc = DateTime.UtcNow
            };
            db.LedgerTransactions.Add(transaction);
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transaction.LedgerTransactionId,
                PeriodId = period.PeriodId, BuildingId = "B1", ApartmentId = "A1",
                EntryKind = LedgerEntryKind.Deposit, SignedAmount = 250m, CurrencyCode = "EGP",
                EffectiveAtUtc = DateTime.UtcNow, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.Query(http, "page=0&pageSize=500&type=DEPOSIT&status=confirmed"));

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        var body = MobileWalletHostCoverageS03.ReadBody(context);
        Assert.Contains("\"page\":1", body);
        Assert.Contains("\"pageSize\":100", body);
        Assert.Contains("\"totalTransactions\":1", body);
        Assert.Contains("250", body);
        Assert.Contains("\"pendingDeposits\":[{", body);
        Assert.Contains("125", body);
    }

    [Fact]
    public async Task Admin_wallet_summary_is_returned_for_the_latest_period()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Admin());

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Contains(DateTime.UtcNow.ToString("yyyy-MM"), MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Admin_wallet_summary_is_forbidden_without_the_wallet_read_permission()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using (var db = database.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.ToListAsync());
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(WalletRoute, database.Admin());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }
}
