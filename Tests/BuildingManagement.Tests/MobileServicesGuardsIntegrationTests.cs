using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile services endpoints' guards: wrong-role callers are
/// forbidden and invalid payloads are rejected before anything is written.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileServicesGuardsIntegrationTests
{
    private const string DeviceId = "integration-device-services";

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
    public async Task MarkingAnUnknownNotificationAsRead_ReturnsNotFound()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsync(
            $"/api/v1/mobile/notifications/{Guid.NewGuid():N}/read", null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Announcement_WithoutTheDispatchPermission_IsForbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync(
            "/api/v1/mobile/announcements", new { title = "", body = "Body" });

        Assert.True(response.StatusCode == HttpStatusCode.Forbidden, "actual " + (int)response.StatusCode);
    }

    [SqlServerFact]
    public async Task Announcement_AsAResident_IsForbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsJsonAsync(
            "/api/v1/mobile/announcements", new { title = "Title", body = "Body" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task MaintenanceRequest_WithAnEmptyTitle_IsRejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PostAsJsonAsync(
            "/api/v1/mobile/maintenance", new { title = "", description = "Leak" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task MaintenanceRequest_AsAnAdmin_IsForbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync(
            "/api/v1/mobile/maintenance", new { title = "Broken door", description = "Details" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task MaintenanceStatus_ForAnUnknownRequest_ReturnsNotFound()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/maintenance/{Guid.NewGuid():N}/status", new { status = "done" });

        Assert.True(response.StatusCode == HttpStatusCode.NotFound, "actual " + (int)response.StatusCode);
    }

    [SqlServerFact]
    public async Task MaintenanceStatus_AsAResident_IsForbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var response = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/maintenance/{Guid.NewGuid():N}/status", new { status = "in_progress" });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
