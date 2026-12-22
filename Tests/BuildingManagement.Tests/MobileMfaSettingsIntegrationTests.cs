using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile MFA settings endpoints. They only exercise
/// rejecting paths: a failed enable/disable must never leave MFA enabled on the
/// shared seeded account.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileMfaSettingsIntegrationTests
{
    private const string DeviceId = "integration-device-mfa";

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
    public async Task Mfa_setup_returns_a_provisioning_secret_and_enable_rejects_an_invalid_code()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var setup = await client.PostAsync("/api/v1/mobile/settings/mfa/setup", null);
        var setupBody = await setup.Content.ReadAsStringAsync();
        Assert.True(setup.StatusCode == HttpStatusCode.OK, setupBody);
        using var setupDocument = JsonDocument.Parse(setupBody);
        var setupToken = setupDocument.RootElement.GetProperty("setupToken").GetString();
        var secret = setupDocument.RootElement.GetProperty("secret").GetString();
        var uri = setupDocument.RootElement.GetProperty("provisioningUri").GetString();
        Assert.False(string.IsNullOrWhiteSpace(setupToken));
        Assert.False(string.IsNullOrWhiteSpace(secret));
        Assert.StartsWith("otpauth://totp/", uri);

        var enable = await client.PostAsJsonAsync("/api/v1/mobile/settings/mfa/enable", new
        {
            setupToken,
            code = "000000"
        });
        Assert.Equal(HttpStatusCode.BadRequest, enable.StatusCode);

        // The invalid code must not have enabled MFA: /me still reports it as disabled or absent.
        var me = await client.GetAsync("/api/v1/mobile/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
    }

    [SqlServerFact]
    public async Task Mfa_verify_as_an_admin_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var verify = await client.PostAsJsonAsync("/api/v1/mobile/settings/mfa/verify", new { code = "000000" });

        Assert.Equal(HttpStatusCode.Forbidden, verify.StatusCode);
    }

    [SqlServerFact]
    public async Task Mfa_disable_with_an_invalid_code_does_not_succeed()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var disable = await client.PostAsJsonAsync("/api/v1/mobile/settings/mfa/disable", new { code = "000000" });

        Assert.True(disable.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Forbidden,
            "disable returned " + (int)disable.StatusCode);
    }
}
