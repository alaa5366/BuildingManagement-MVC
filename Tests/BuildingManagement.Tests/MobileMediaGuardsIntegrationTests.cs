using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile media endpoints: role scoping, endpoint validation
/// and the not-found guards of the DVR/camera resources.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileMediaGuardsIntegrationTests
{
    private const string DeviceId = "integration-device-media";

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
    public async Task Admin_can_read_the_dvr_inventory()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.GetAsync("/api/v1/mobile/media/dvrs");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Media_endpoints_are_forbidden_for_residents()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var read = await client.GetAsync("/api/v1/mobile/media/dvrs");
        var create = await client.PostAsJsonAsync("/api/v1/mobile/media/dvrs", new
        {
            name = "DVR", ipAddress = "192.168.1.50", port = 554,
            brand = "brand", username = "user", password = "pass"
        });

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [SqlServerFact]
    public async Task Creating_a_dvr_with_a_public_ip_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/media/dvrs", new
        {
            name = "DVR", ipAddress = "8.8.8.8", port = 554,
            brand = "brand", username = "user", password = "pass"
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Updating_an_unknown_dvr_returns_not_found()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PutAsJsonAsync($"/api/v1/mobile/media/dvrs/{Guid.NewGuid():D}", new
        {
            name = "DVR", ipAddress = "192.168.1.50", port = 554,
            brand = "brand", username = "user", newPassword = (string?)null, isActive = true
        });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Adding_a_camera_to_an_unknown_dvr_returns_not_found()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync(
            $"/api/v1/mobile/media/dvrs/{Guid.NewGuid():D}/cameras",
            new { name = "Camera", channel = 1, rtspPath = (string?)null });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
