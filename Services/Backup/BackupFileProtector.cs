using System.Security.Cryptography;
using System.Text;

namespace BuildingManagementMvc.Services;

/// <summary>
/// تشفير ملفات النسخ الاحتياطي المخزنة على قرص السيرفر (AES-GCM).
/// </summary>
/// <remarks>
/// <para>
/// <b>الصيغة (v1):</b> <c>"BMENC1\0" | nonce[12] | tag[16] | ciphertext</c>
/// </para>
/// <para>
/// <b>الصيغة (v2، ذات إصدار مفتاح):</b>
/// <c>"BMENC2\0" | versionLength[1] | versionUtf8 | nonce[12] | tag[16] | ciphertext</c>
/// </para>
/// <para>
/// <b>ملاحظة:</b> الملفات القديمة غير المشفرة لسه بتتقرا (بنكتشفها من الـ header)،
/// وملفات v1 لسه بتتقرا بعد تدوير المفتاح (PR9).
/// </para>
/// </remarks>
public static class BackupFileProtector
{
    private static readonly byte[] MagicV1 = Encoding.ASCII.GetBytes("BMENC1\0");
    private static readonly byte[] MagicV2 = Encoding.ASCII.GetBytes("BMENC2\0");
    private const int NonceSize = 12;
    private const int TagSize = 16;

    /// <summary>Legacy key version used by existing backups before key versioning existed.</summary>
    public const string DefaultKeyVersion = "backup-file-protector-v1";

    private static readonly object Sync = new();
    private static List<KeyEntry> _keys = [];
    private static KeyEntry _active = null!;

    private sealed record KeyEntry(string Version, byte[] Key, bool IsLegacyDerivation);

    /// <summary>
    /// يهيّئ الخدمة بالمفتاح السري (الإصدار القديم v1).
    /// </summary>
    /// <param name="secret">المفتاح السري من الـ configuration.</param>
    /// <remarks>
    /// لازم تتنادى مرة واحدة في <c>Program.cs</c> قبل الاستخدام.
    /// </remarks>
    public static void Initialize(string secret) => Initialize(secret, DefaultKeyVersion);

    /// <summary>
    /// Initializes a versioned key ring so backups can be rotated without invalidating archives
    /// already on disk (finding PR9). Retired secrets are supplied by version from the secret store.
    /// </summary>
    /// <param name="secret">The active encryption secret.</param>
    /// <param name="activeKeyVersion">Identifier recorded on newly written backup artifacts.</param>
    /// <param name="retiredSecrets">Retired secrets keyed by their version; <c>DefaultKeyVersion</c> identifies a rotated v1 secret.</param>
    public static void Initialize(
        string secret,
        string activeKeyVersion,
        IReadOnlyDictionary<string, string>? retiredSecrets = null)
    {
        if (string.IsNullOrWhiteSpace(secret))
            throw new ArgumentException("A backup encryption secret is required.", nameof(secret));
        if (string.IsNullOrWhiteSpace(activeKeyVersion) || activeKeyVersion.Length > 128)
            throw new ArgumentException("A valid backup key version is required.", nameof(activeKeyVersion));

        var activeIsLegacy = string.Equals(activeKeyVersion, DefaultKeyVersion, StringComparison.Ordinal);
        var activeEntry = new KeyEntry(
            activeKeyVersion,
            activeIsLegacy ? DeriveLegacyKey(secret) : DeriveVersionedKey(secret, activeKeyVersion),
            activeIsLegacy);

        var keys = new List<KeyEntry> { activeEntry };
        if (retiredSecrets is not null)
        {
            foreach (var (version, retiredSecret) in retiredSecrets)
            {
                if (string.IsNullOrWhiteSpace(version) || version.Length > 128 ||
                    string.IsNullOrWhiteSpace(retiredSecret)) continue;
                if (keys.Any(x => string.Equals(x.Version, version, StringComparison.Ordinal))) continue;
                var isLegacy = string.Equals(version, DefaultKeyVersion, StringComparison.Ordinal);
                keys.Add(new KeyEntry(version,
                    isLegacy ? DeriveLegacyKey(retiredSecret) : DeriveVersionedKey(retiredSecret, version),
                    isLegacy));
            }
        }

        // Always keep the active secret as a v1 candidate: deployments rotating from an unversioned
        // v1 secret to a new version still need to read v1 backups written with the same secret.
        if (!activeIsLegacy && !keys.Any(x => x.IsLegacyDerivation))
            keys.Add(new KeyEntry(DefaultKeyVersion, DeriveLegacyKey(secret), true));

        lock (Sync)
        {
            _keys = keys;
            _active = activeEntry;
        }
    }

    /// <summary>Gets the key version stamped on newly created backups.</summary>
    public static string ActiveKeyVersion
    {
        get { lock (Sync) return _active?.Version ?? DefaultKeyVersion; }
    }

    /// <summary>
    /// بيتحقق لو الملف مشفّر (بيبدأ بـ Magic header).
    /// </summary>
    /// <param name="data">محتوى الملف.</param>
    /// <returns><c>true</c> لو الملف مشفّر.</returns>
    public static bool IsProtected(byte[] data) =>
        data.Length >= MagicV1.Length + NonceSize + TagSize &&
        (data.AsSpan(0, MagicV1.Length).SequenceEqual(MagicV1) ||
         data.Length >= MagicV2.Length + 1 + NonceSize + TagSize &&
         data.AsSpan(0, MagicV2.Length).SequenceEqual(MagicV2));

    /// <summary>
    /// يشفّر الملف بـ AES-GCM باستخدام المفتاح النشط.
    /// </summary>
    /// <param name="plain">المحتوى الأصلي.</param>
    /// <returns>المحتوى المشفّر (مع الـ Magic header).</returns>
    /// <exception cref="InvalidOperationException">
    /// لو <see cref="Initialize(string)"/> مش اتنادت.
    /// </exception>
    public static byte[] Protect(byte[] plain)
    {
        KeyEntry active;
        List<KeyEntry> keys;
        lock (Sync)
        {
            active = _active ?? throw new InvalidOperationException("BackupFileProtector is not initialized");
            keys = _keys;
        }

        var isLegacy = active.IsLegacyDerivation;
        var magic = isLegacy ? MagicV1 : MagicV2;
        var versionBytes = isLegacy ? [] : Encoding.UTF8.GetBytes(active.Version);
        var aad = new byte[magic.Length + (isLegacy ? 0 : 1) + versionBytes.Length];
        Buffer.BlockCopy(magic, 0, aad, 0, magic.Length);
        if (!isLegacy) aad[magic.Length] = (byte)versionBytes.Length;
        Buffer.BlockCopy(versionBytes, 0, aad, magic.Length + (isLegacy ? 0 : 1), versionBytes.Length);

        var nonce = RandomNumberGenerator.GetBytes(NonceSize);
        var tag = new byte[TagSize];
        var cipher = new byte[plain.Length];
        using (var gcm = new AesGcm(active.Key, TagSize))
            gcm.Encrypt(nonce, plain, cipher, tag, aad);

        var all = new byte[aad.Length + NonceSize + TagSize + cipher.Length];
        Buffer.BlockCopy(aad, 0, all, 0, aad.Length);
        Buffer.BlockCopy(nonce, 0, all, aad.Length, NonceSize);
        Buffer.BlockCopy(tag, 0, all, aad.Length + NonceSize, TagSize);
        Buffer.BlockCopy(cipher, 0, all, aad.Length + NonceSize + TagSize, cipher.Length);
        return all;
    }

    /// <summary>
    /// يفك تشفير الملف (بما في ذلك الملفات القديمة غير المشفرة أو المشفّرة بمفتاح متقاعد).
    /// </summary>
    /// <param name="data">المحتوى المشفّر (أو القديم غير المشفّر).</param>
    /// <returns>المحتوى الأصلي.</returns>
    /// <exception cref="CryptographicException">
    /// لو الملف معدّل أو المفتاح مختلف.
    /// </exception>
    public static byte[] Unprotect(byte[] data)
    {
        if (!IsProtected(data)) return data;

        List<KeyEntry> keys;
        lock (Sync)
        {
            if (_active is null) throw new InvalidOperationException("BackupFileProtector is not initialized");
            keys = _keys;
        }

        var isV2 = data.AsSpan(0, MagicV2.Length).SequenceEqual(MagicV2);
        var magic = isV2 ? MagicV2 : MagicV1;
        string? version = null;
        var offset = magic.Length;
        if (isV2)
        {
            var versionLength = data[offset++];
            if (versionLength == 0 || offset + versionLength + NonceSize + TagSize > data.Length)
                throw new CryptographicException("Invalid backup encryption header.");
            version = Encoding.UTF8.GetString(data, offset, versionLength);
            offset += versionLength;
        }

        var aad = new byte[offset];
        Buffer.BlockCopy(data, 0, aad, 0, offset);
        var nonce = data.AsSpan(offset, NonceSize);
        var tag = data.AsSpan(offset + NonceSize, TagSize);
        var cipher = data.AsSpan(offset + NonceSize + TagSize);

        var candidates = version is null
            ? keys.Where(x => x.IsLegacyDerivation).ToList()
            : keys.Where(x => !x.IsLegacyDerivation &&
                              string.Equals(x.Version, version, StringComparison.Ordinal)).ToList();
        if (candidates.Count == 0)
            throw new CryptographicException($"Backup encryption key version '{version ?? DefaultKeyVersion}' is unavailable.");

        foreach (var candidate in candidates)
        {
            var plain = new byte[cipher.Length];
            try
            {
                using var gcm = new AesGcm(candidate.Key, TagSize);
                gcm.Decrypt(nonce, cipher, tag, plain, aad);
                return plain;
            }
            catch (AuthenticationTagMismatchException)
            {
                // Try the next candidate key with the same version (e.g. rotated v1 secret).
            }
        }
        throw new CryptographicException("The backup file could not be authenticated with any available key.");
    }

    private static byte[] DeriveLegacyKey(string secret) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes("backup-file-v1"));

    private static byte[] DeriveVersionedKey(string secret, string version) =>
        HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes($"backup-file-v2:{version}"));
}
