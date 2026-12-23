using BuildingManagementMvc.Services;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Signs the seeded platform SuperAdmin in for the mobile API. The seeded account has a
/// deterministic authenticator enrollment, so the login either returns a token directly
/// or a second-factor challenge that is completed with a computed TOTP code.
/// </summary>
internal static class MobileSignIn
{
    internal const string SuperAdminEmail = "superadmin@example.invalid";

    internal static async Task<string> SuperAdminAccessTokenAsync(
        IntegrationAppFactory factory, string deviceId = "integration-device-superadmin")
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = SuperAdminEmail,
            credential = E2EDatabaseSeeder.Pin,
            deviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        if (document.RootElement.TryGetProperty("accessToken", out var token) &&
            !string.IsNullOrWhiteSpace(token.GetString()))
            return token.GetString()!;

        Assert.True(document.RootElement.GetProperty("requiresMfa").GetBoolean(), body);
        var challenge = document.RootElement.GetProperty("mfaChallengeToken").GetString();
        var code = TotpAuthenticator.GenerateCode(E2EDatabaseSeeder.SuperAdminTotpSecret, DateTimeOffset.UtcNow);
        var verify = await client.PostAsJsonAsync("/api/v1/mobile/auth/mfa/verify", new
        {
            challengeToken = challenge,
            code,
            deviceId
        });
        var verifyBody = await verify.Content.ReadAsStringAsync();
        Assert.True(verify.StatusCode == HttpStatusCode.OK, verifyBody);
        using var verifyDocument = JsonDocument.Parse(verifyBody);
        return verifyDocument.RootElement.GetProperty("accessToken").GetString()!;
    }
}
