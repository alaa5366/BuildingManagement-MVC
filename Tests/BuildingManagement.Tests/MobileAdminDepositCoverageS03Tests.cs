using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for the administrator deposit reads on the mobile wallet API
/// (MobileApiRegistration.Wallet2.cs): the resolved-deposit history and the pending
/// queue, including their role, feature, permission, and building-scope guards.
/// </summary>
public sealed class MobileAdminDepositCoverageS03Tests
{
    private const string HistoryRoute = "GET /api/v1/mobile/deposits/history";
    private const string PendingRoute = "GET /api/v1/mobile/deposits/pending";

    [Fact]
    public async Task Admin_history_returns_resolved_deposits()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await database.AddDepositAsync(PaymentDepositStatus.Confirmed);
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(HistoryRoute, database.Admin());

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        var body = MobileWalletHostCoverageS03.ReadBody(context);
        Assert.Contains("\"totalCount\":1", body);
        Assert.Contains("confirmed", body);
    }

    [Fact]
    public async Task History_requires_an_admin_role()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(HistoryRoute, database.Resident());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task History_requires_the_deposit_read_permission()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using (var db = database.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.ToListAsync());
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(HistoryRoute, database.Admin());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task History_requires_the_wallet_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(HistoryRoute, database.Admin());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task History_requires_a_building_claim()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(HistoryRoute, database.Admin(buildingId: null));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Admin_pending_queue_returns_pending_deposits()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await database.AddDepositAsync();
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(PendingRoute, database.Admin());

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        var body = MobileWalletHostCoverageS03.ReadBody(context);
        Assert.Contains("\"totalCount\":1", body);
        Assert.Contains("Apt 7", body);
    }

    [Fact]
    public async Task Pending_queue_requires_an_admin_role()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(PendingRoute, database.Resident());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Pending_queue_requires_the_deposit_read_permission()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using (var db = database.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.ToListAsync());
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(PendingRoute, database.Admin());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }
}
