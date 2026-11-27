using System.Security.Cryptography;
using System.Text;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Data.SqlClient;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

/// <summary>
/// Optional SQL integration tests. Set BM_MOBILE_SESSIONS_TEST_CONNECTION to an isolated
/// database with mobile-refresh-sessions.sql applied; these tests never use production.
/// </summary>
public sealed class MobileSessionStoreIntegrationTests
{
    private static string? ConnectionString =>
        Environment.GetEnvironmentVariable("BM_MOBILE_SESSIONS_TEST_CONNECTION");

    [Fact]
    public async Task Refresh_token_rotation_detects_replay_and_revokes_the_session_family()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return;

        var store = new MobileSessionStore(CreateDbContextFactory());
        var accountId = Guid.NewGuid().ToString("D");
        var oldToken = RandomToken();
        var newToken = RandomToken();
        var deviceId = Guid.NewGuid().ToString("N");
        try
        {
            var auth = CreateAuth(accountId, "resident");
            var context = new MobileContextDto("resident", "Integration Resident", "BLD-TEST", "APT-1",
                auth.TenantId, ["notification.self.read"]);
            await store.CreateAsync(auth, context, deviceId, oldToken,
                DateTimeOffset.UtcNow.AddMinutes(30), CancellationToken.None);

            var rotated = await store.RotateAsync(oldToken, deviceId, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.NotNull(rotated);
            await store.CompleteRotationAsync(rotated!, newToken,
                DateTimeOffset.UtcNow.AddMinutes(30), CancellationToken.None);

            // Reusing the old token is treated as replay and revokes every active token for the account.
            var replay = await store.RotateAsync(oldToken, deviceId, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Null(replay);
            var familyToken = await store.RotateAsync(newToken, deviceId, DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Null(familyToken);
        }
        finally
        {
            await DeleteAccountSessionsAsync(accountId);
        }
    }

    [Fact]
    public async Task Mfa_challenge_is_device_bound_limited_to_five_attempts_and_one_time()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return;

        var store = new MobileMfaChallengeStore(CreateDbContextFactory());
        var accountId = Guid.NewGuid().ToString("D");
        var deviceId = Guid.NewGuid().ToString("N");
        var token = RandomToken();
        var auth = CreateAuth(accountId, "admin");
        var context = new MobileContextDto("admin", "Integration Admin", "BLD-TEST", null,
            auth.TenantId, ["maintenance.manage"]);
        try
        {
            await store.CreateAsync(auth, context, deviceId, token,
                DateTimeOffset.UtcNow.AddMinutes(5), CancellationToken.None);

            var wrongDevice = await store.GetAndIncrementAttemptAsync(token, Guid.NewGuid().ToString("N"),
                DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Null(wrongDevice);

            for (var attempt = 0; attempt < 5; attempt++)
            {
                var challenge = await store.GetAndIncrementAttemptAsync(token, deviceId,
                    DateTimeOffset.UtcNow, CancellationToken.None);
                Assert.NotNull(challenge);
                Assert.Equal(accountId, challenge!.AccountId);
            }

            var exhausted = await store.GetAndIncrementAttemptAsync(token, deviceId,
                DateTimeOffset.UtcNow, CancellationToken.None);
            Assert.Null(exhausted);
        }
        finally
        {
            await DeleteChallengeAsync(token);
        }
    }

    private static IDbContextFactory<AppDbContext> CreateDbContextFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(ConnectionString!)
            .Options;
        return new PooledDbContextFactory<AppDbContext>(options);
    }

    private static AuthResult CreateAuth(string accountId, string role)
    {
        var auth = AuthResult.Ok(accountId, role, "mobile-test@example.invalid", "Integration Test",
            ["BLD-TEST"], role == "resident" ? "APT-1" : null, permissions: ["notification.self.read", "maintenance.manage"]);
        auth.UsesTargetIdentity = true;
        auth.SecurityStamp = Guid.NewGuid().ToString("N");
        auth.TenantId = Guid.NewGuid();
        return auth;
    }

    private static string RandomToken() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));

    private static async Task DeleteAccountSessionsAsync(string accountId)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "DELETE dbo.MobileRefreshSessions WHERE AccountId=@account", connection);
        command.Parameters.AddWithValue("@account", accountId);
        await command.ExecuteNonQueryAsync();
    }

    private static async Task DeleteChallengeAsync(string token)
    {
        await using var connection = new SqlConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = new SqlCommand(
            "DELETE dbo.MobileMfaChallenges WHERE TokenHash=@hash", connection);
        command.Parameters.AddWithValue("@hash", SHA256.HashData(Encoding.UTF8.GetBytes(token)));
        await command.ExecuteNonQueryAsync();
    }
}
