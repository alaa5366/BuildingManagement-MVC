using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>Integration tests for the JWT-protected mobile API.</summary>
public class MobileApiIntegrationTests
{
    [SqlServerFact]
    public async Task Login_WithSeededResident_ReturnsTokenAndProfile()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000099",
            credential = E2EDatabaseSeeder.Pin,
            deviceId = "integration-device-0001"
        });

        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK, body);

        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var me = await client.GetAsync("/api/v1/mobile/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [SqlServerFact]
    public async Task Login_WithUnknownIdentifier_ReturnsUnauthorized()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000098",
            credential = "000000",
            deviceId = "integration-device-0001"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }
}
