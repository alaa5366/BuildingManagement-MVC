using BuildingManagement.SqlServerIntegration;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>Web-page integration tests that sign in as the seeded building administrator.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class AdminWebIntegrationTests
{
    [SqlServerFact]
    public async Task Admin_pages_render_after_sign_in()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000088", E2EDatabaseSeeder.Pin, "admin:");
        await WebSignIn.AssertSignedInAsync(client, "/AdminHome");

        var results = new List<string>();
        foreach (var path in new[]
        {
            "/AdminHome", "/AdminApts", "/AdminResidents", "/Wallet", "/Expenses",
            "/Revenues", "/Categories", "/Polls", "/Maintenance", "/Notifications",
            "/Reports", "/Dvrs", "/Settings/Building", "/AuditLog", "/Help", "/PhoneCorrection"
        })
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK)
                results.Add(path + " returned " + (int)response.StatusCode);
        }

        Assert.True(results.Count == 0, string.Join(Environment.NewLine, results));

        // These platform pages are restricted to SuperAdmin, which a building admin is not.
        foreach (var path in new[]
        {
            "/Permissions", "/ApplicationLogs", "/SystemHealth", "/IdentityGovernance",
            "/AccountManagement", "/Admins", "/ResidentAccountProvisioning", "/LanguageManagement"
        })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    /// <summary>
    /// End-to-end coverage for the production financial-period close action (finding DB11):
    /// form, antiforgery token, admin permission, actor resolution, close stamp and audit event.
    /// Uses an isolated future period so other tests still see the current month as open.
    /// </summary>
    [SqlServerFact]
    public async Task Admin_can_close_a_financial_period_from_the_wallet_page()
    {
        const string periodKey = "2099-01";
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(IntegrationAppFactory.ConnectionString!,
                o => o.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery))
            .Options;
        Guid periodId;
        await using (var db = new AppDbContext(options))
        {
            var existing = await db.FinancialPeriods.SingleOrDefaultAsync(
                x => x.BuildingId == E2EDatabaseSeeder.BuildingId && x.PeriodKey == periodKey);
            if (existing is null)
            {
                existing = new FinancialPeriodEntity
                {
                    PeriodId = Guid.NewGuid(),
                    BuildingId = E2EDatabaseSeeder.BuildingId,
                    PeriodKey = periodKey,
                    TimeZoneId = "UTC",
                    Status = FinancialPeriodStatus.Open,
                    StartsAtUtc = new DateTime(2098, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                    EndsAtUtc = new DateTime(2098, 2, 1, 0, 0, 0, DateTimeKind.Utc),
                    CreatedAtUtc = DateTime.UtcNow
                };
                db.FinancialPeriods.Add(existing);
                await db.SaveChangesAsync();
            }
            periodId = existing.PeriodId;
        }

        try
        {
            await using var factory = new IntegrationAppFactory();
            var client = await WebSignIn.SignInAsync(factory, "01000000088", E2EDatabaseSeeder.Pin, "admin:");
            var page = await client.GetStringAsync($"/Wallet?month={periodKey}");
            Assert.Contains("name=\"periodId\"", page);
            var token = WebSignIn.ExtractToken(page);
            Assert.False(string.IsNullOrWhiteSpace(token));
            Assert.Equal(periodId.ToString("D"), WebSignIn.ExtractHidden(page, "periodId"));

            // Anti-forgery must be enforced on the state-changing endpoint.
            var forged = await client.PostAsync("/FinancialPeriods/Close", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["periodId"] = periodId.ToString("D"),
                    ["month"] = periodKey
                }));
            Assert.Equal(HttpStatusCode.BadRequest, forged.StatusCode);

            var response = await client.PostAsync("/FinancialPeriods/Close", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["__RequestVerificationToken"] = token,
                    ["periodId"] = periodId.ToString("D"),
                    ["month"] = periodKey,
                    ["reason"] = "E2E month-end close"
                }));
            // The test client follows the action's redirect back to Wallet by default.
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);

            await using var verify = new AppDbContext(options);
            var period = await verify.FinancialPeriods.SingleAsync(x => x.PeriodId == periodId);
            Assert.Equal(FinancialPeriodStatus.Closed, period.Status);
            Assert.NotEqual(Guid.Empty, period.ClosedByAccountId);
            Assert.Equal("E2E month-end close", period.CloseReason);
            Assert.NotNull(period.ClosedAtUtc);
            Assert.True(await verify.AuditEvents.AnyAsync(x =>
                x.EventType == "FinancialPeriodClosed" && x.ResourceReference == periodId.ToString("D")));
        }
        finally
        {
            await using var cleanup = new AppDbContext(options);
            // Business audit events are append-only; retain the event and remove only
            // the isolated future period created by this test.
            var period = await cleanup.FinancialPeriods.SingleOrDefaultAsync(x => x.PeriodId == periodId);
            if (period is not null) cleanup.FinancialPeriods.Remove(period);
            await cleanup.SaveChangesAsync();
        }
    }
}
