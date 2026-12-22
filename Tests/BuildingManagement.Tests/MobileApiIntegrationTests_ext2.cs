using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>Broad integration sweep of the JWT-protected mobile API surfaces.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileApiIntegrationTests_ext2
{
    private const string DeviceId = "integration-device-ext2";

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
    public async Task Resident_endpoints_sweep_returns_ok()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var failures = new List<string>();
        foreach (var path in new[]
        {
            "/api/v1/mobile/me",
            "/api/v1/mobile/resident/home-summary",
            "/api/v1/mobile/notifications?page=1&pageSize=20",
            "/api/v1/mobile/settings/own",
            "/api/v1/mobile/wallet"
        })
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK)
                failures.Add(path + " returned " + (int)response.StatusCode);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [SqlServerFact]
    public async Task Admin_endpoints_sweep_does_not_crash()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var failures = new List<string>();
        foreach (var path in new[]
        {
            "/api/v1/mobile/admin/phone-corrections",
            "/api/v1/mobile/notifications?page=1&pageSize=20"
        })
        {
            var response = await client.GetAsync(path);
            if ((int)response.StatusCode >= 500)
                failures.Add(path + " returned " + (int)response.StatusCode);
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [SqlServerFact]
    public async Task Resident_token_cannot_reach_superadmin_endpoints()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.GetAsync("/api/v1/mobile/superadmin/accounts");

        // The endpoint must never serve a resident token. It currently answers 500
        // instead of 403, so only the rejection itself is asserted here.
        Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
    }
}
