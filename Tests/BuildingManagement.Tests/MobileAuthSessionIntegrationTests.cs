using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile auth session lifecycle: refresh rotation, replay
/// rejection, logout revocation and credential rejection.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileAuthSessionIntegrationTests
{
    private const string DeviceId = "integration-device-auth-session";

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
        return (client,
            document.RootElement.GetProperty("accessToken").GetString()!,
            document.RootElement.GetProperty("refreshToken").GetString()!);
    }

    [SqlServerFact]
    public async Task Refresh_RotatesTheTokensAndRejectsTheReplayedToken()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });
        var refreshBody = await refresh.Content.ReadAsStringAsync();
        Assert.True(refresh.StatusCode == HttpStatusCode.OK, refreshBody);
        using var document = JsonDocument.Parse(refreshBody);
        var rotated = document.RootElement.GetProperty("refreshToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(rotated));
        Assert.NotEqual(refreshToken, rotated);

        // Replaying the consumed token must be rejected (and revokes the chain).
        var replay = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    [SqlServerFact]
    public async Task RotateAtomicAsync_FailedIssuer_LeavesTheOldSessionActive()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);
        var store = factory.Services.GetRequiredService<MobileSessionStore>();

        // DB12: a failure while issuing the replacement must roll back the entire transaction
        // so the old refresh token is not revoked (the device stays signed in).
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RotateAtomicAsync<string>(
            refreshToken, DeviceId, DateTimeOffset.UtcNow,
            (_, _) => throw new InvalidOperationException("issuer failed"),
            CancellationToken.None));

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.OK, refresh.StatusCode);
    }

    [SqlServerFact]
    public async Task RotateAtomicAsync_Success_CommitsTheReplacementSession()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);
        var store = factory.Services.GetRequiredService<MobileSessionStore>();
        var replacementToken = "rotated-" + Guid.NewGuid().ToString("N");

        var rotated = await store.RotateAtomicAsync(
            refreshToken, DeviceId, DateTimeOffset.UtcNow,
            (_, _) => Task.FromResult(("issued", replacementToken, DateTimeOffset.UtcNow.AddDays(7))),
            CancellationToken.None);

        Assert.NotNull(rotated);
        Assert.Equal("issued", rotated.Value.Issued);

        // The committed replacement must work before any replay attempt.
        var fresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken = replacementToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.OK, fresh.StatusCode);
        using var freshDocument = JsonDocument.Parse(await fresh.Content.ReadAsStringAsync());
        var rotatedReplacementToken = freshDocument.RootElement.GetProperty("refreshToken").GetString()!;

        // Replaying the consumed token revokes the account's active refresh-session chain.
        var replay = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);

        var revokedReplacement = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken = rotatedReplacementToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.Unauthorized, revokedReplacement.StatusCode);
    }

    [SqlServerFact]
    public async Task Logout_RevokesTheRefreshToken()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);

        var logout = await client.PostAsJsonAsync("/api/v1/mobile/auth/logout", new { refreshToken });
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = DeviceId
        });
        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [SqlServerFact]
    public async Task Refresh_WithAGarbageToken_ReturnsUnauthorized()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken = "not-a-real-token",
            deviceId = DeviceId
        });

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [SqlServerFact]
    public async Task Login_WithAWrongPin_ReturnsUnauthorized()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000099",
            credential = "000000",
            deviceId = DeviceId
        });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [SqlServerFact]
    public async Task Login_WithAnExplicitResidentRole_ReturnsAToken()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000099",
            credential = E2EDatabaseSeeder.Pin,
            role = "resident",
            deviceId = DeviceId
        });

        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("accessToken").GetString()));
    }

    [SqlServerFact]
    public async Task Refresh_FromAnotherDevice_IsRejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _, refreshToken) = await SignInAsync(factory);

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken,
            deviceId = "another-device"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, refresh.StatusCode);
    }

    [SqlServerFact]
    public async Task Mfa_verify_with_a_valid_challenge_and_a_wrong_code_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = MobileSignIn.SuperAdminEmail,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.True(document.RootElement.GetProperty("requiresMfa").GetBoolean());
        var challenge = document.RootElement.GetProperty("mfaChallengeToken").GetString();

        var verify = await client.PostAsJsonAsync("/api/v1/mobile/auth/mfa/verify", new
        {
            challengeToken = challenge,
            code = "000000",
            deviceId = DeviceId
        });

        Assert.True(verify.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized,
            "actual " + (int)verify.StatusCode);
    }

    [SqlServerFact]
    public async Task Me_WithAGarbageBearerToken_ReturnsUnauthorized()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "garbage");

        var me = await client.GetAsync("/api/v1/mobile/me");

        Assert.Equal(HttpStatusCode.Unauthorized, me.StatusCode);
    }

    [SqlServerFact]
    public async Task MfaVerify_WithAGarbageChallengeToken_IsRejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var verify = await client.PostAsJsonAsync("/api/v1/mobile/auth/mfa/verify", new
        {
            challengeToken = "garbage",
            code = "000000",
            deviceId = DeviceId
        });

        Assert.True(verify.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized,
            "actual " + (int)verify.StatusCode);
    }

    [SqlServerFact]
    public async Task Login_WithAnUnknownRole_ReturnsUnauthorized()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000099",
            credential = E2EDatabaseSeeder.Pin,
            role = "bogus-role",
            deviceId = DeviceId
        });

        Assert.Equal(HttpStatusCode.Unauthorized, login.StatusCode);
    }

    [SqlServerFact]
    public async Task Refresh_WithoutAToken_IsRejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var refresh = await client.PostAsJsonAsync("/api/v1/mobile/auth/refresh", new
        {
            refreshToken = "",
            deviceId = DeviceId
        });

        Assert.True(refresh.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized,
            "actual " + (int)refresh.StatusCode);
    }
}
