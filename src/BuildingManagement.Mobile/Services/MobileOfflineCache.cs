using System.Security.Cryptography;
using System.Text.Json;

namespace BuildingManagement.Mobile.Services;

/// <summary>Encrypted, context-bound cache for read-only mobile snapshots.</summary>
public sealed class MobileOfflineCache
{
    private const string KeyName = "bm.mobile.offline.key";
    private static readonly TimeSpan MaximumAge = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync<T>(string name, string scope, T value, CancellationToken ct = default)
    {
        ValidateName(name);
        if (string.IsNullOrWhiteSpace(scope) || scope.Length > 512) throw new ArgumentException("A valid cache scope is required.", nameof(scope));
        var key = await GetOrCreateKeyAsync();
        var envelope = new CacheEnvelope<T>(scope, DateTimeOffset.UtcNow, value);
        var plain = JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions);
        var nonce = RandomNumberGenerator.GetBytes(12);
        var tag = new byte[16];
        var cipher = new byte[plain.Length];
        using (var aes = new AesGcm(key, tag.Length)) aes.Encrypt(nonce, plain, cipher, tag);
        var payload = new byte[nonce.Length + tag.Length + cipher.Length];
        Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
        Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
        Buffer.BlockCopy(cipher, 0, payload, nonce.Length + tag.Length, cipher.Length);
        var path = GetPath(name);
        Directory.CreateDirectory(FileSystem.AppDataDirectory);
        await File.WriteAllBytesAsync(path, payload, ct);
        CryptographicOperations.ZeroMemory(plain);
        CryptographicOperations.ZeroMemory(cipher);
    }

    public async Task<T?> LoadAsync<T>(string name, string scope, CancellationToken ct = default)
    {
        ValidateName(name);
        if (string.IsNullOrWhiteSpace(scope) || scope.Length > 512) return default;
        var path = GetPath(name);
        if (!File.Exists(path)) return default;
        try
        {
            var key = await SecureStorage.Default.GetAsync(KeyName);
            if (string.IsNullOrWhiteSpace(key)) return default;
            var keyBytes = Convert.FromBase64String(key);
            if (keyBytes.Length != 32) return default;
            var payload = await File.ReadAllBytesAsync(path, ct);
            if (payload.Length < 28) return default;
            var nonce = payload.AsSpan(0, 12).ToArray();
            var tag = payload.AsSpan(12, 16).ToArray();
            var cipher = payload.AsSpan(28).ToArray();
            var plain = new byte[cipher.Length];
            using (var aes = new AesGcm(keyBytes, tag.Length)) aes.Decrypt(nonce, cipher, tag, plain);
            var envelope = JsonSerializer.Deserialize<CacheEnvelope<T>>(plain, JsonOptions);
            CryptographicOperations.ZeroMemory(plain);
            CryptographicOperations.ZeroMemory(cipher);
            if (envelope is null || !string.Equals(envelope.Scope, scope, StringComparison.Ordinal) ||
                DateTimeOffset.UtcNow - envelope.SavedAtUtc > MaximumAge || envelope.SavedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
                return default;
            return envelope.Value;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException or IOException or InvalidOperationException)
        {
            return default;
        }
    }

    public static Task ClearAllAsync()
    {
        try
        {
            if (Directory.Exists(FileSystem.AppDataDirectory))
            {
                foreach (var file in Directory.EnumerateFiles(FileSystem.AppDataDirectory, "bm-offline-*.cache"))
                {
                    try { File.Delete(file); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
        finally
        {
            try { SecureStorage.Default.Remove(KeyName); }
            catch (Exception) { }
        }
        return Task.CompletedTask;
    }
    private static async Task<byte[]> GetOrCreateKeyAsync()
    {
        var stored = await SecureStorage.Default.GetAsync(KeyName);
        if (!string.IsNullOrWhiteSpace(stored))
        {
            try
            {
                var existing = Convert.FromBase64String(stored);
                if (existing.Length == 32) return existing;
            }
            catch (FormatException) { SecureStorage.Default.Remove(KeyName); }
        }
        var key = RandomNumberGenerator.GetBytes(32);
        await SecureStorage.Default.SetAsync(KeyName, Convert.ToBase64String(key));
        return key;
    }

    private static string GetPath(string name) => Path.Combine(FileSystem.AppDataDirectory, $"bm-offline-{name}.cache");

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 40 || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new ArgumentException("Invalid offline cache name.", nameof(name));
    }

    private sealed record CacheEnvelope<T>(string Scope, DateTimeOffset SavedAtUtc, T Value);
}