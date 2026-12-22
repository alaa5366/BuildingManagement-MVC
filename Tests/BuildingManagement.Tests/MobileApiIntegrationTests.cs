using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>Integration tests for the JWT-protected mobile API.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileApiIntegrationTests
{
    private const string DeviceId = "integration-device-0001";

    private static async Task<(HttpClient Client, string AccessToken, string RefreshToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier = "01000000099")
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
        var refreshToken = document.RootElement.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        Assert.False(string.IsNullOrWhiteSpace(refreshToken));
        return (client, accessToken!, refreshToken!);
    }

    private static void Authorize(HttpClient client, string accessToken) =>
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

    private static async Task AssertAllOkAsync(HttpClient client, params string[] paths)
    {
        var failures = new List<string>();
        foreach (var path in paths)
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK)
                failures.Add(path + " returned " + (int)response.StatusCode);
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [SqlServerFact]
    public async Task Login_WithSeededResident_ReturnsTokenAndProfile()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var me = await client.GetAsync("/api/v1/mobile/me");

        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [SqlServerFact]
    public async Task Anonymous_mobile_endpoints_are_available()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        await AssertAllOkAsync(client,
            "/api/v1/mobile/info",
            "/api/v1/mobile/health/ready");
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
            deviceId = DeviceId
        });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [SqlServerFact]
    public async Task Me_WithoutToken_ReturnsUnauthorized()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var me = await client.GetAsync("/api/v1/mobile/me");

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [SqlServerFact]
    public async Task Notifications_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/notifications?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task SettingsOwn_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/settings/own");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Refresh_WithRefreshToken_RotatesTheSession()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });

        var body = await refresh.Content.ReadAsStringAsync();
        Assert.True(refresh.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("accessToken").GetString()));
    }

    [SqlServerFact]
    public async Task Wallet_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/wallet");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Announcements_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/announcements?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Maintenance_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/maintenance?page=1&pageSize=20");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Polls_WithToken_ReturnsOk()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/polls");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task SuperAdmin_platform_endpoints_are_available()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "superadmin@example.invalid",
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));

        using var document = JsonDocument.Parse(body);
        Authorize(client, document.RootElement.GetProperty("accessToken").GetString()!);

        await AssertAllOkAsync(client,
            "/api/v1/mobile/superadmin/overview",
            "/api/v1/mobile/superadmin/subscriptions",
            "/api/v1/mobile/superadmin/plans",
            "/api/v1/mobile/superadmin/plans/features",
            "/api/v1/mobile/superadmin/buildings?page=1&pageSize=20",
            "/api/v1/mobile/superadmin/buildings/" + E2EDatabaseSeeder.BuildingId,
            "/api/v1/mobile/superadmin/demo-requests?page=1&pageSize=20",
            "/api/v1/mobile/superadmin/payments",
            "/api/v1/mobile/superadmin/audit?page=1&pageSize=25");

        // These require a fresh MFA step-up, which the seeded SuperAdmin does not have.
        foreach (var path in new[]
        {
            "/api/v1/mobile/superadmin/accounts?page=1&pageSize=20",
            "/api/v1/mobile/superadmin/admins",
            "/api/v1/mobile/platform/permissions",
            "/api/v1/mobile/platform/languages?missingOnly=false",
            "/api/v1/mobile/settings/global",
            "/api/v1/mobile/platform/backups"
        })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [SqlServerFact]
    public async Task Admin_mobile_endpoints_are_available()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory, "01000000088");

        Authorize(client, accessToken);
        await AssertAllOkAsync(client,
            "/api/v1/mobile/settings/building",
            "/api/v1/mobile/qr/apartments",
            "/api/v1/mobile/admin/phone-corrections",
            "/api/v1/mobile/maintenance?page=1&pageSize=20",
            "/api/v1/mobile/polls",
            "/api/v1/mobile/building-management",
            "/api/v1/mobile/admin/residents",
            "/api/v1/mobile/finance/categories",
            "/api/v1/mobile/finance/expenses",
            "/api/v1/mobile/finance/revenues",
            "/api/v1/mobile/reports/financial",
            "/api/v1/mobile/media/dvrs");

        // Not part of a building admin's scope: the notifications permission is not in the
        // catalog, global settings are SuperAdmin-only, and deposits are resident-scoped.
        foreach (var path in new[]
        {
            "/api/v1/mobile/notifications?page=1&pageSize=20",
            "/api/v1/mobile/settings/buildings",
            "/api/v1/mobile/deposits/pending",
            "/api/v1/mobile/deposits/history"
        })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }

    [SqlServerFact]
    public async Task Resident_home_summary_is_available()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.GetAsync("/api/v1/mobile/resident/home-summary");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Resident_can_mark_notifications_read()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.PostAsync("/api/v1/mobile/notifications/read-all", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Resident_can_update_own_settings()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.PutAsJsonAsync("/api/v1/mobile/settings/own", new
        {
            displayName = "E2E Resident",
            // Echo the current contact values so this is not treated as a contact change.
            primaryPhone = E2EDatabaseSeeder.Phone,
            whatsapp = E2EDatabaseSeeder.Phone,
            notificationPreferences = new { whatsApp = true, email = true, inApp = true }
        });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.NoContent, body);
    }

    [SqlServerFact]
    public async Task Resident_can_create_a_maintenance_request()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);

        Authorize(client, accessToken);
        var response = await client.PostAsJsonAsync("/api/v1/mobile/maintenance", new
        {
            title = "Leaking tap",
            description = "The kitchen tap is leaking.",
            category = "plumbing"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Deposit_create_is_idempotent_per_command_id()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, accessToken, _) = await SignInAsync(factory);
        Authorize(client, accessToken);

        var commandId = Guid.NewGuid().ToString("D");
        var payload = new { amount = 50m, commandId, note = "E2E deposit" };

        var first = await client.PostAsJsonAsync("/api/v1/mobile/deposits", payload);
        var firstBody = await first.Content.ReadAsStringAsync();
        Assert.True(first.StatusCode == HttpStatusCode.OK, firstBody);

        var second = await client.PostAsJsonAsync("/api/v1/mobile/deposits", payload);
        var secondBody = await second.Content.ReadAsStringAsync();
        Assert.True(second.StatusCode == HttpStatusCode.OK, secondBody);

        using var firstDocument = JsonDocument.Parse(firstBody);
        using var secondDocument = JsonDocument.Parse(secondBody);
        var depositId = firstDocument.RootElement.GetProperty("id").GetString();
        Assert.Equal(
            depositId,
            secondDocument.RootElement.GetProperty("id").GetString());

        // No receipt was attached, so the receipt endpoint must not return a file.
        var receipt = await client.GetAsync("/api/v1/mobile/deposits/" + depositId + "/receipt");
        Assert.Equal(HttpStatusCode.NotFound, receipt.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_can_update_a_resident_maintenance_request()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();

        var (residentClient, residentToken, _) = await SignInAsync(factory);
        Authorize(residentClient, residentToken);
        var created = await residentClient.PostAsJsonAsync("/api/v1/mobile/maintenance", new
        {
            title = "Broken door",
            description = "The entrance door does not close.",
            category = "general"
        });
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.OK, createdBody);
        using var createdDocument = JsonDocument.Parse(createdBody);
        var maintenanceId = createdDocument.RootElement.GetProperty("id").GetString();

        var (adminClient, adminToken, _) = await SignInAsync(factory, "01000000088");
        Authorize(adminClient, adminToken);
        var patch = await adminClient.PatchAsJsonAsync(
            "/api/v1/mobile/maintenance/" + maintenanceId + "/status",
            new { status = "inprogress", reason = "Checked by the admin." });
        var patchBody = await patch.Content.ReadAsStringAsync();

        Assert.True(patch.StatusCode == HttpStatusCode.OK, patchBody);
    }

    [SqlServerFact]
    public async Task Logout_WithRefreshToken_ReturnsNoContent()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);

        var logout = await client.PostAsJsonAsync("/api/v1/mobile/auth/logout", new { refreshToken });

        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);
    }
}
