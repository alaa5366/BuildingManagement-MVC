using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile finance endpoints: read access for admins, and the
/// guards that reject residents and malformed commands before anything is posted.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileFinanceGuardsIntegrationTests
{
    private const string DeviceId = "integration-device-finance";

    private static async Task<(HttpClient Client, string AccessToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (client, accessToken!);
    }

    [SqlServerFact]
    public async Task Admin_can_read_the_expenses_and_revenues_of_the_current_month()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var expenses = await client.GetAsync("/api/v1/mobile/finance/expenses");
        var revenues = await client.GetAsync("/api/v1/mobile/finance/revenues");

        Assert.True(expenses.StatusCode == HttpStatusCode.OK, "expenses " + (int)expenses.StatusCode);
        Assert.True(revenues.StatusCode == HttpStatusCode.OK, "revenues " + (int)revenues.StatusCode);
    }

    [SqlServerFact]
    public async Task Finance_read_with_an_invalid_month_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var expenses = await client.GetAsync("/api/v1/mobile/finance/expenses?month=2026-13");
        var revenues = await client.GetAsync("/api/v1/mobile/finance/revenues?month=2026-13");

        Assert.Equal(HttpStatusCode.BadRequest, expenses.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, revenues.StatusCode);
    }

    [SqlServerFact]
    public async Task Finance_read_as_resident_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var expenses = await client.GetAsync("/api/v1/mobile/finance/expenses");

        Assert.Equal(HttpStatusCode.Forbidden, expenses.StatusCode);
    }

    [SqlServerFact]
    public async Task Posting_an_expense_with_an_invalid_command_id_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/finance/expenses", new
        {
            month = "",
            categoryId = "cat-1",
            note = "note",
            amount = 10m,
            date = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            commandId = "not-a-guid"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Posting_an_expense_as_resident_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/finance/expenses", new
        {
            month = "",
            categoryId = "cat-1",
            note = "note",
            amount = 10m,
            date = DateTime.UtcNow.ToString("yyyy-MM-dd"),
            commandId = Guid.NewGuid().ToString("D")
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Reversing_an_expense_without_a_reason_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync(
            $"/api/v1/mobile/finance/expenses/{Guid.NewGuid():D}/reverse",
            new { reason = "  ", commandId = Guid.NewGuid().ToString("D") });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
