using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

/// <summary>Persists short-lived mobile MFA challenges in SQL Server.</summary>
public sealed class MobileMfaChallengeStore(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>Stores a hashed MFA challenge for the authenticated login attempt.</summary>
    public async Task CreateAsync(
        AuthResult auth, MobileContextDto context, string deviceId,
        string challengeToken, DateTimeOffset expiresAt, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.MobileMfaChallenges
              (ChallengeId,TokenHash,AccountId,DeviceId,Role,SecurityStamp,Email,DisplayName,
               BuildingId,ApartmentId,TenantId,PermissionsJson,CreatedAtUtc,ExpiresAtUtc,Attempts)
            VALUES
              ({Guid.NewGuid()},{Hash(challengeToken)},{auth.Uid!},{deviceId},{context.Role},{auth.SecurityStamp ?? ""},
               {auth.Email ?? ""},{auth.Name ?? ""},{context.BuildingId ?? string.Empty},{context.ApartmentId},
               {context.TenantId},{JsonSerializer.Serialize(context.Permissions)},SYSUTCDATETIME(),{expiresAt.UtcDateTime},0)
            """, ct);
    }

    /// <summary>Atomically reads a valid challenge under an update lock and increments its attempt counter.</summary>
    public async Task<MobileMfaChallenge?> GetAndIncrementAttemptAsync(
        string challengeToken, string deviceId, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var hash = Hash(challengeToken);
        var challenge = await db.Database.SqlQuery<MobileMfaChallenge>($"""
            SELECT TOP(1) ChallengeId,AccountId,DeviceId,Role,SecurityStamp,Email,DisplayName,
                   BuildingId,ApartmentId,TenantId,PermissionsJson
            FROM dbo.MobileMfaChallenges WITH(UPDLOCK,HOLDLOCK)
            WHERE TokenHash={hash} AND DeviceId={deviceId} AND ConsumedAtUtc IS NULL
              AND ExpiresAtUtc>{now.UtcDateTime} AND Attempts<5
            """).FirstOrDefaultAsync(ct);
        if (challenge is null)
        {
            await transaction.RollbackAsync(ct);
            return null;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileMfaChallenges SET Attempts=Attempts+1 WHERE ChallengeId={challenge.ChallengeId} AND ConsumedAtUtc IS NULL", ct);
        await transaction.CommitAsync(ct);
        return challenge;
    }

    /// <summary>Marks an unconsumed, unexpired challenge as used; returns <c>true</c> when this call consumed it.</summary>
    public async Task<bool> ConsumeAsync(Guid challengeId, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var affected = await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileMfaChallenges SET ConsumedAtUtc=SYSUTCDATETIME() WHERE ChallengeId={challengeId} AND ConsumedAtUtc IS NULL AND ExpiresAtUtc>SYSUTCDATETIME() AND Attempts<=5", ct);
        return affected == 1;
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}

/// <summary>Identity snapshot stored with a pending mobile MFA challenge.</summary>
public sealed record MobileMfaChallenge(
    Guid ChallengeId, string AccountId, string DeviceId, string Role, string SecurityStamp,
    string Email, string DisplayName, string BuildingId, string? ApartmentId,
    Guid? TenantId, string PermissionsJson)
{
    /// <summary>Rehydrates the authenticated identity associated with this challenge.</summary>
    public AuthResult ToAuthResult()
    {
        var permissions = JsonSerializer.Deserialize<List<string>>(PermissionsJson) ?? [];
        var result = AuthResult.Ok(AccountId, Role, Email, DisplayName, string.IsNullOrWhiteSpace(BuildingId) ? [] : [BuildingId], ApartmentId,
            permissions: permissions);
        result.Success = true;
        result.UsesTargetIdentity = true;
        result.SecurityStamp = SecurityStamp;
        result.TenantId = TenantId;
        return result;
    }

    /// <summary>Rehydrates the mobile building/tenant context associated with this challenge.</summary>
    public MobileContextDto ToContext() =>
        new(Role, DisplayName, string.IsNullOrWhiteSpace(BuildingId) ? null : BuildingId, ApartmentId, TenantId,
            JsonSerializer.Deserialize<List<string>>(PermissionsJson) ?? []);
}
