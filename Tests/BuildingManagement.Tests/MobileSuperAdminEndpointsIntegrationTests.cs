using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile superadmin platform endpoints: a building admin
/// must stay out of every platform surface.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileSuperAdminEndpointsIntegrationTests
{
    private const string DeviceId = "integration-device-superadmin";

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
    public async Task BuildingAdmin_cannot_use_the_superadmin_endpoints()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var accounts = await client.GetAsync("/api/v1/mobile/superadmin/accounts?page=1&pageSize=20");
        var admins = await client.GetAsync("/api/v1/mobile/superadmin/admins");
        var delete = await client.DeleteAsync($"/api/v1/mobile/superadmin/admins/{Guid.NewGuid():D}");
        var languages = await client.GetAsync("/api/v1/mobile/platform/languages?missingOnly=false");
        var backups = await client.GetAsync("/api/v1/mobile/platform/backups");

        Assert.Equal(HttpStatusCode.Forbidden, accounts.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, admins.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, languages.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, backups.StatusCode);
    }
}
