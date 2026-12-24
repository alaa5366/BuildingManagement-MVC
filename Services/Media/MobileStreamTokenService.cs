using System.Security.Cryptography;
using System.Text;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Issues and validates short-lived stream tokens so an HLS player can fetch a
/// camera playlist and its segments without a bearer header on every request.
/// The token binds one camera to an expiry and is signed with the platform key.
/// </summary>
public sealed class MobileStreamTokenService
{
    private readonly byte[] _key;

    public MobileStreamTokenService(IConfiguration configuration)
    {
        var secret = configuration["Encryption:SecretKey"]
            ?? configuration["Qr:SecretKey"]
            ?? "building-management-dev-stream-key";
        _key = Encoding.UTF8.GetBytes(secret);
    }

    /// <summary>Creates a signed, expiring stream token for one camera.</summary>
    public string Create(string cameraId, TimeSpan lifetime)
    {
        var expires = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        var payload = $"{cameraId}|{expires}";
        var signature = Sign(payload);
        return Base64UrlEncode(Encoding.UTF8.GetBytes(payload + "|" + signature));
    }

    /// <summary>Validates the token signature and expiry and returns its camera.</summary>
    public bool TryValidate(string? token, out string cameraId)
    {
        cameraId = "";
        if (string.IsNullOrWhiteSpace(token) || token.Length > 4096) return false;
        try
        {
            var decoded = Encoding.UTF8.GetString(Base64UrlDecode(token));
            var parts = decoded.Split('|');
            if (parts.Length != 3) return false;
            var candidate = parts[0];
            if (candidate.Length is 0 or > 64) return false;
            if (!long.TryParse(parts[1], out var expires) ||
                DateTimeOffset.UtcNow.ToUnixTimeSeconds() > expires) return false;
            var expected = Sign(candidate + "|" + parts[1]);
            if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(expected), Encoding.UTF8.GetBytes(parts[2])))
                return false;
            cameraId = candidate;
            return true;
        }
        catch
        {
            cameraId = "";
            return false;
        }
    }

    private string Sign(string payload)
    {
        using var hmac = new HMACSHA256(_key);
        return Convert.ToHexString(hmac.ComputeHash(Encoding.UTF8.GetBytes(payload)));
    }

    private static string Base64UrlEncode(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static byte[] Base64UrlDecode(string value)
    {
        var padded = value.Replace('-', '+').Replace('_', '/');
        padded = padded.PadRight(padded.Length + (4 - padded.Length % 4) % 4, '=');
        return Convert.FromBase64String(padded);
    }
}
