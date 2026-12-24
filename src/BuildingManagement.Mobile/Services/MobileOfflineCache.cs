using System.Security.Cryptography;
using System.Text.Json;

namespace BuildingManagement.Mobile.Services;

/// <summary>Encrypted, context-bound cache for read-only mobile snapshots.</summary>
public sealed class MobileOfflineCache
{
    private const string KeyName = "bm.mobile.offline.key";
    private const int MaximumPayloadBytes = 8 * 1024 * 1024;
    private static readonly TimeSpan MaximumAge = TimeSpan.FromHours(24);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task SaveAsync<T>(string name, string scope, T value, CancellationToken ct = default)
    {
        ValidateName(name);
        ValidateScope(scope);

        byte[]? key = null;
        byte[]? plain = null;
        byte[]? cipher = null;
        byte[]? payload = null;
        var temporaryPath = GetPath(name) + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            key = await GetOrCreateKeyAsync();
            var envelope = new CacheEnvelope<T>(scope, DateTimeOffset.UtcNow, value);
            plain = JsonSerializer.SerializeToUtf8Bytes(envelope, JsonOptions);
            if (plain.Length > MaximumPayloadBytes)
                throw new InvalidOperationException("The offline snapshot exceeds the supported cache size.");

            var nonce = RandomNumberGenerator.GetBytes(12);
            var tag = new byte[16];
            cipher = new byte[plain.Length];
            using (var aes = new AesGcm(key, tag.Length))
                aes.Encrypt(nonce, plain, cipher, tag);

            payload = new byte[nonce.Length + tag.Length + cipher.Length];
            Buffer.BlockCopy(nonce, 0, payload, 0, nonce.Length);
            Buffer.BlockCopy(tag, 0, payload, nonce.Length, tag.Length);
            Buffer.BlockCopy(cipher, 0, payload, nonce.Length + tag.Length, cipher.Length);

            Directory.CreateDirectory(FileSystem.AppDataDirectory);
            await File.WriteAllBytesAsync(temporaryPath, payload, ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporaryPath, GetPath(name), true);
        }
        finally
        {
            Zero(key);
            Zero(plain);
            Zero(cipher);
            Zero(payload);
            TryDelete(temporaryPath);
        }
    }

    public async Task<T?> LoadAsync<T>(string name, string scope, CancellationToken ct = default)
    {
        ValidateName(name);
        if (string.IsNullOrWhiteSpace(scope) || scope.Length > 512) return default;

        var path = GetPath(name);
        if (!File.Exists(path)) return default;

        byte[]? keyBytes = null;
        byte[]? payload = null;
        byte[]? cipher = null;
        byte[]? plain = null;
        try
        {
            var storedKey = await SecureStorage.Default.GetAsync(KeyName);
            if (string.IsNullOrWhiteSpace(storedKey)) return default;
            keyBytes = Convert.FromBase64String(storedKey);
            if (keyBytes.Length != 32) return default;
            var info = new FileInfo(path);
            if (info.Length < 28 || info.Length > MaximumPayloadBytes + 28)
            {
                TryDelete(path);
                return default;
            }

            payload = await File.ReadAllBytesAsync(path, ct);
            if (payload.Length < 28 || payload.Length > MaximumPayloadBytes + 28)
            {
                TryDelete(path);
                return default;
            }

            var nonce = payload.AsSpan(0, 12).ToArray();
            var tag = payload.AsSpan(12, 16).ToArray();
            cipher = payload.AsSpan(28).ToArray();
            plain = new byte[cipher.Length];

            using (var aes = new AesGcm(keyBytes, tag.Length))
                aes.Decrypt(nonce, cipher, tag, plain);

            var envelope = JsonSerializer.Deserialize<CacheEnvelope<T>>(plain, JsonOptions);
            if (envelope is null ||
                !string.Equals(envelope.Scope, scope, StringComparison.Ordinal) ||
                DateTimeOffset.UtcNow - envelope.SavedAtUtc > MaximumAge ||
                envelope.SavedAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
            {
                TryDelete(path);
                return default;
            }

            return envelope.Value;
        }
        catch (Exception ex) when (ex is CryptographicException or FormatException or JsonException
            or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            TryDelete(path);
            return default;
        }
        finally
        {
            Zero(keyBytes);
            Zero(payload);
            Zero(cipher);
            Zero(plain);
        }
    }

    public static Task ClearAllAsync()
    {
        try
        {
            if (Directory.Exists(FileSystem.AppDataDirectory))
            {
                foreach (var file in Directory.EnumerateFiles(FileSystem.AppDataDirectory, "bm-offline-*.cache"))
                    TryDelete(file);
                foreach (var file in Directory.EnumerateFiles(FileSystem.AppDataDirectory, "bm-offline-*.tmp"))
                    TryDelete(file);
            }
        }
        finally
        {
            // Best-effort key removal on shutdown; platform secure storage may be unavailable.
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
                Zero(existing);
            }
            catch (FormatException) { /* corrupt or legacy key material: regenerate below */ }
            SecureStorage.Default.Remove(KeyName);
        }

        var key = RandomNumberGenerator.GetBytes(32);
        try
        {
            await SecureStorage.Default.SetAsync(KeyName, Convert.ToBase64String(key));
            return key;
        }
        catch
        {
            Zero(key);
            throw;
        }
    }

    private static string GetPath(string name) =>
        Path.Combine(FileSystem.AppDataDirectory, $"bm-offline-{name}.cache");

    private static void ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 40 ||
            name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-'))
            throw new ArgumentException("Invalid offline cache name.", nameof(name));
    }

    private static void ValidateScope(string scope)
    {
        if (string.IsNullOrWhiteSpace(scope) || scope.Length > 512)
            throw new ArgumentException("A valid cache scope is required.", nameof(scope));
    }

    private static void Zero(byte[]? bytes)
    {
        if (bytes is not null) CryptographicOperations.ZeroMemory(bytes);
    }

    private static void TryDelete(string path)
    {
        // Best-effort cleanup of a temporary or stale cache file.
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed record CacheEnvelope<T>(string Scope, DateTimeOffset SavedAtUtc, T Value);
}
