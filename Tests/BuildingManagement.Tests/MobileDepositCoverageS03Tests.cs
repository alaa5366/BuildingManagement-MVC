using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for resident deposit creation on the mobile wallet API
/// (MobileApiRegistration.Wallet2.cs): role/feature guards, payload validation,
/// financial-period conflicts, idempotency, and the successful pending submission.
/// </summary>
public sealed class MobileDepositCoverageS03Tests
{
    private const string CreateRoute = "POST /api/v1/mobile/deposits";

    private static string CurrentMonth => DateTime.UtcNow.ToString("yyyy-MM");

    private static string DepositJson(decimal amount = 10m, string? note = "note",
        string? month = null, string? commandId = null) =>
        JsonSerializer.Serialize(new
        {
            amount,
            note,
            month = month ?? CurrentMonth,
            commandId = commandId ?? Guid.NewGuid().ToString("D")
        });

    private static Task<HttpContext> PostAsync(MobileWalletHostCoverageS03 host,
        ClaimsPrincipal user, string json) =>
        host.InvokeAsync(CreateRoute, user, http => MobileWalletHostCoverageS03.JsonBody(http, json));

    [Fact]
    public async Task Admin_cannot_create_a_deposit()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Admin(), DepositJson());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Resident_without_an_apartment_cannot_create_a_deposit()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(apartmentId: null), DepositJson());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Deposit_creation_requires_the_wallet_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), DepositJson());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    public static TheoryData<string> InvalidDeposits => new()
    {
        DepositJson(amount: 0m),
        DepositJson(amount: -5m),
        DepositJson(amount: 1.23456m),
        DepositJson(amount: 1_000_000_000_000_000m),
        DepositJson(note: new string('x', 1001)),
        DepositJson(commandId: "not-a-guid"),
        DepositJson(commandId: Guid.Empty.ToString("D"))
    };

    [Theory]
    [MemberData(nameof(InvalidDeposits))]
    public async Task Deposit_with_invalid_data_is_rejected(string json)
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), json);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("deposit", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Deposit_with_an_invalid_month_is_rejected()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), DepositJson(month: "2026-13"));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("month", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Deposit_for_a_missing_financial_period_conflicts()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), DepositJson(month: "2020-01"));

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
    }

    [Fact]
    public async Task Deposit_submitted_outside_the_period_window_conflicts()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await database.SetPeriodWindowAsync(DateTime.UtcNow.AddDays(5), DateTime.UtcNow.AddDays(35));
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), DepositJson());

        Assert.Equal(StatusCodes.Status409Conflict, context.Response.StatusCode);
    }

    [Fact]
    public async Task Resident_can_create_a_pending_deposit()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(), DepositJson(amount: 42.5m));

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        var body = MobileWalletHostCoverageS03.ReadBody(context);
        Assert.Contains("\"status\":\"pending\"", body);
        Assert.Contains("\"currencyCode\":\"EGP\"", body);
        await using var db = database.CreateDbContext();
        Assert.Equal(42.5m, (await db.PaymentDeposits.SingleAsync()).Amount);
    }

    [Fact]
    public async Task Repeated_command_id_with_a_different_amount_conflicts()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);
        var commandId = Guid.NewGuid().ToString("D");

        var first = await PostAsync(host, database.Resident(), DepositJson(amount: 10m, commandId: commandId));
        var second = await PostAsync(host, database.Resident(), DepositJson(amount: 20m, commandId: commandId));

        Assert.Equal(StatusCodes.Status200OK, first.Response.StatusCode);
        Assert.Equal(StatusCodes.Status409Conflict, second.Response.StatusCode);
    }

    [Fact]
    public async Task Deposit_with_an_overlong_apartment_claim_is_rejected_by_the_workflow()
    {
        var longApartment = new string('a', 65);
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using (var db = database.CreateDbContext())
        {
            var now = DateTime.UtcNow;
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = MobileWalletDatabaseCoverageS03.BuildingId,
                ApartmentId = longApartment, PersonId = database.ResidentPersonId,
                OccupancyType = 1, ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now.AddDays(-1)
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = database.ResidentAccountId,
                RoleKey = "resident", ScopeType = 2,
                ScopeBuildingId = MobileWalletDatabaseCoverageS03.BuildingId, ScopeApartmentId = longApartment,
                ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
            });
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await PostAsync(host, database.Resident(apartmentId: longApartment), DepositJson());

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("deposit", MobileWalletHostCoverageS03.ReadBody(context));
    }
}
