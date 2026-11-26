using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;
using Microsoft.Data.SqlClient;

public sealed class MobileMfaChallengeStore(string connectionString)
{
    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(ct);
        return connection;
    }

    public async Task CreateAsync(
        AuthResult auth, MobileContextDto context, string deviceId,
        string challengeToken, DateTimeOffset expiresAt, CancellationToken ct)
    {
        const string sql = """
            INSERT dbo.MobileMfaChallenges
              (ChallengeId,TokenHash,AccountId,DeviceId,Role,SecurityStamp,Email,DisplayName,
               BuildingId,ApartmentId,TenantId,PermissionsJson,CreatedAtUtc,ExpiresAtUtc,Attempts)
            VALUES
              (@id,@hash,@account,@device,@role,@stamp,@email,@name,
               @building,@apartment,@tenant,@permissions,SYSUTCDATETIME(),@expires,0)
            """;
        await using var connection = await OpenAsync(ct);
        await using var command = new SqlCommand(sql, connection);
        command.Parameters.AddWithValue("@id", Guid.NewGuid());
        command.Parameters.AddWithValue("@hash", Hash(challengeToken));
        command.Parameters.AddWithValue("@account", auth.Uid!);
        command.Parameters.AddWithValue("@device", deviceId);
        command.Parameters.AddWithValue("@role", context.Role);
        command.Parameters.AddWithValue("@stamp", auth.SecurityStamp ?? "");
        command.Parameters.AddWithValue("@email", auth.Email ?? "");
        command.Parameters.AddWithValue("@name", auth.Name ?? "");
        command.Parameters.AddWithValue("@building", context.BuildingId ?? string.Empty);
        command.Parameters.AddWithValue("@apartment", (object?)context.ApartmentId ?? DBNull.Value);
        command.Parameters.AddWithValue("@tenant", (object?)context.TenantId ?? DBNull.Value);
        command.Parameters.AddWithValue("@permissions", JsonSerializer.Serialize(context.Permissions));
        command.Parameters.AddWithValue("@expires", expiresAt.UtcDateTime);
        await command.ExecuteNonQueryAsync(ct);
    }

    public async Task<MobileMfaChallenge?> GetAndIncrementAttemptAsync(
        string challengeToken, string deviceId, DateTimeOffset now, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(ct);
        const string selectSql = """
            SELECT TOP(1) ChallengeId,AccountId,DeviceId,Role,SecurityStamp,Email,DisplayName,
                   BuildingId,ApartmentId,TenantId,PermissionsJson
            FROM dbo.MobileMfaChallenges WITH(UPDLOCK,HOLDLOCK)
            WHERE TokenHash=@hash AND DeviceId=@device AND ConsumedAtUtc IS NULL
              AND ExpiresAtUtc>@now AND Attempts<5
            """;
        await using var select = new SqlCommand(selectSql, connection, transaction);
        select.Parameters.AddWithValue("@hash", Hash(challengeToken));
        select.Parameters.AddWithValue("@device", deviceId);
        select.Parameters.AddWithValue("@now", now.UtcDateTime);
        await using var reader = await select.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            await reader.DisposeAsync();
            await transaction.RollbackAsync(ct);
            return null;
        }

        var challenge = new MobileMfaChallenge(
            reader.GetGuid(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
            reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
            reader.IsDBNull(8) ? null : reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.GetString(10));
        await reader.DisposeAsync();

        await using var update = new SqlCommand(
            "UPDATE dbo.MobileMfaChallenges SET Attempts=Attempts+1 WHERE ChallengeId=@id AND ConsumedAtUtc IS NULL", connection, transaction);
        update.Parameters.AddWithValue("@id", challenge.ChallengeId);
        await update.ExecuteNonQueryAsync(ct);
        await transaction.CommitAsync(ct);
        return challenge;
    }

    public async Task<bool> ConsumeAsync(Guid challengeId, CancellationToken ct)
    {
        await using var connection = await OpenAsync(ct);
        await using var command = new SqlCommand(
            "UPDATE dbo.MobileMfaChallenges SET ConsumedAtUtc=SYSUTCDATETIME() WHERE ChallengeId=@id AND ConsumedAtUtc IS NULL AND ExpiresAtUtc>SYSUTCDATETIME() AND Attempts<=5",
            connection);
        command.Parameters.AddWithValue("@id", challengeId);
        return await command.ExecuteNonQueryAsync(ct) == 1;
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}

public sealed record MobileMfaChallenge(
    Guid ChallengeId, string AccountId, string DeviceId, string Role, string SecurityStamp,
    string Email, string DisplayName, string BuildingId, string? ApartmentId,
    Guid? TenantId, string PermissionsJson)
{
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

    public MobileContextDto ToContext() =>
        new(Role, DisplayName, string.IsNullOrWhiteSpace(BuildingId) ? null : BuildingId, ApartmentId, TenantId,
            JsonSerializer.Deserialize<List<string>>(PermissionsJson) ?? []);
}
