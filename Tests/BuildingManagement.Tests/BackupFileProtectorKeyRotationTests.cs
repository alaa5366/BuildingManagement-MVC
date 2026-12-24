using System.Security.Cryptography;
using System.Text;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>Covers versioned backup encryption keys and rotation (finding PR9).</summary>
public sealed class BackupFileProtectorKeyRotationTests : IDisposable
{
    private const string SecretV1 = "v1-backup-secret-0123456789";
    private const string SecretV2 = "v2-backup-secret-0123456789";
    private const string VersionV2 = "backup-key-2027-01";
    private const int MagicV2Length = 7;

    public void Dispose() => BackupFileProtector.Initialize(SecretV1);

    [Fact]
    public void Rotation_PreservesReadabilityOfEarlierVersions()
    {
        BackupFileProtector.Initialize(SecretV1);
        var legacyPayload = Encoding.UTF8.GetBytes("legacy-v1-archive");
        var legacyArchive = BackupFileProtector.Protect(legacyPayload);
        Assert.StartsWith("BMENC1\0", Encoding.ASCII.GetString(legacyArchive, 0, 7));

        // Rotate both the secret and the key version, escrowing the retired v1 secret.
        BackupFileProtector.Initialize(SecretV2, VersionV2,
            new Dictionary<string, string> { [BackupFileProtector.DefaultKeyVersion] = SecretV1 });
        Assert.Equal(VersionV2, BackupFileProtector.ActiveKeyVersion);

        var rotatedPayload = Encoding.UTF8.GetBytes("rotated-v2-archive");
        var rotatedArchive = BackupFileProtector.Protect(rotatedPayload);
        Assert.StartsWith("BMENC2\0", Encoding.ASCII.GetString(rotatedArchive, 0, 7));
        Assert.Contains(VersionV2, Encoding.UTF8.GetString(rotatedArchive));

        Assert.Equal(legacyPayload, BackupFileProtector.Unprotect(legacyArchive));
        Assert.Equal(rotatedPayload, BackupFileProtector.Unprotect(rotatedArchive));
        Assert.NotEqual(rotatedArchive, BackupFileProtector.Protect(rotatedPayload));
    }

    [Fact]
    public void Unprotect_RejectsTamperedArchiveAndMissingRetiredKey()
    {
        BackupFileProtector.Initialize(SecretV1);
        var archive = BackupFileProtector.Protect(Encoding.UTF8.GetBytes("important data"));
        archive[^1] ^= 0xFF;
        Assert.ThrowsAny<CryptographicException>(() => BackupFileProtector.Unprotect(archive));

        BackupFileProtector.Initialize(SecretV1);
        var versioned = BackupFileProtector.Protect(Encoding.UTF8.GetBytes("important data"));

        BackupFileProtector.Initialize(SecretV2, VersionV2);
        Assert.ThrowsAny<CryptographicException>(() => BackupFileProtector.Unprotect(versioned));

        // A v2 archive advertising an unknown key version fails closed.
        BackupFileProtector.Initialize(SecretV2, VersionV2);
        var v2 = BackupFileProtector.Protect(Encoding.UTF8.GetBytes("important data"));
        v2[MagicV2Length] = 1;
        v2[MagicV2Length + 1] = (byte)'X';
        var missing = Assert.Throws<CryptographicException>(() => BackupFileProtector.Unprotect(v2));
        Assert.Contains("unavailable", missing.Message);
    }

    [Fact]
    public void Initialize_RejectsInvalidKeyVersion()
    {
        Assert.Throws<ArgumentException>(() =>
            BackupFileProtector.Initialize(SecretV1, " "));
        Assert.Throws<ArgumentException>(() =>
            BackupFileProtector.Initialize(SecretV1, new string('v', 129)));
        Assert.Throws<ArgumentException>(() =>
            BackupFileProtector.Initialize(" "));
    }
}
