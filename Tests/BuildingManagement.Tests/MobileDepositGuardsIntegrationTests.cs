using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile deposit endpoints: malformed deposits are rejected
/// before anything is written, and wrong-role or unknown-deposit access is refused.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileDepositGuardsIntegrationTests
{
    private const string DeviceId = "integration-device-deposit";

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

    [SqlServerTheory]
    [InlineData(0, "{CMD}", "{MONTH}")]
    [InlineData(10, "not-a-guid", "{MONTH}")]
    [InlineData(10, "{CMD}", "2026-13")]
    public async Task Creating_a_deposit_with_invalid_data_is_rejected(
        decimal amount, string commandId, string month)
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/deposits", new
        {
            amount,
            note = "test",
            commandId = commandId.Replace("{CMD}", Guid.NewGuid().ToString("D")),
            month = month.Replace("{MONTH}", DateTime.UtcNow.ToString("yyyy-MM"))
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Creating_a_deposit_as_an_admin_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/deposits", new
        {
            amount = 10m,
            note = "test",
            commandId = Guid.NewGuid().ToString("D"),
            month = DateTime.UtcNow.ToString("yyyy-MM")
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Attaching_a_receipt_as_json_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{Guid.NewGuid():D}/receipt", new { receipt = "not-a-file" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Attaching_a_receipt_as_an_admin_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync(
            $"/api/v1/mobile/deposits/{Guid.NewGuid():D}/receipt", new { receipt = "not-a-file" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Downloading_the_receipt_of_an_unknown_deposit_returns_not_found()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.GetAsync($"/api/v1/mobile/deposits/{Guid.NewGuid():D}/receipt");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
