using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for invoice issuing on the mobile API (MobileApiRegistration.Wallet2.cs):
/// resident-only guards, feature and month validation, the invoice projection for the
/// current month, unknown apartments, and missing financial periods.
/// </summary>
public sealed class MobileInvoiceCoverageS03Tests
{
    private const string IssueRoute = "POST /api/v1/mobile/invoices/issue";

    private static string CurrentMonth => DateTime.UtcNow.ToString("yyyy-MM");

    [Fact]
    public async Task Issue_invoice_as_admin_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Admin(),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":""}"""));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Issue_invoice_without_an_apartment_claim_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(apartmentId: null),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":""}"""));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Issue_invoice_without_the_invoices_feature_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":""}"""));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Theory]
    [InlineData("2026-13")]
    [InlineData("not-a-month")]
    public async Task Issue_invoice_with_an_invalid_month_is_rejected(string month)
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.JsonBody(http, $$"""{"month":"{{month}}"}"""));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("month", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Issue_invoice_returns_the_invoice_for_the_current_month()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":""}"""));

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        var body = MobileWalletHostCoverageS03.ReadBody(context);
        Assert.Contains("invoiceNumber", body);
        Assert.Contains(CurrentMonth, body);
    }

    [Fact]
    public async Task Issue_invoice_for_an_unknown_apartment_returns_not_found()
    {
        const string unknownApartment = "A404";
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using (var db = database.CreateDbContext())
        {
            db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = MobileWalletDatabaseCoverageS03.BuildingId,
                ApartmentId = unknownApartment, PersonId = database.ResidentPersonId,
                OccupancyType = 1, ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = database.ResidentAccountId,
                RoleKey = "resident", ScopeType = 2,
                ScopeBuildingId = MobileWalletDatabaseCoverageS03.BuildingId, ScopeApartmentId = unknownApartment,
                ValidFromUtc = DateTime.UtcNow.AddMinutes(-1), GrantedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(apartmentId: unknownApartment),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":""}"""));

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Fact]
    public async Task Issue_invoice_for_a_missing_financial_period_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(IssueRoute, database.Resident(),
            http => MobileWalletHostCoverageS03.JsonBody(http, """{"month":"2020-01"}"""));

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
        Assert.Contains("error", MobileWalletHostCoverageS03.ReadBody(context));
    }
}
