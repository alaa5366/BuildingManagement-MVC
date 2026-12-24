using System.Security.Cryptography;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Replicates encrypted scheduled backups to an off-host directory or UNC share (finding PR8).
/// Configured with <c>Backups:OffHostDirectory</c>; when unset, only local storage is used and the
/// operator must arrange off-host copy externally.
/// </summary>
public static class OffHostBackupPublisher
{
    /// <summary>Configuration key for the off-host target directory.</summary>
    public const string ConfigKey = "Backups:OffHostDirectory";

    /// <summary>
    /// Copies <paramref name="localPath"/> to the configured off-host directory and verifies its digest.
    /// Returns the destination path, or <c>null</c> when no off-host target is configured.
    /// </summary>
    public static async Task<string?> PublishAsync(
        IConfiguration? configuration,
        string localPath,
        string fileName,
        byte[] encryptedBytes,
        CancellationToken cancellationToken = default)
    {
        var targetDirectory = configuration?[ConfigKey];
        if (string.IsNullOrWhiteSpace(targetDirectory)) return null;
        if (!Path.IsPathRooted(targetDirectory))
            throw new InvalidOperationException($"{ConfigKey} must be an absolute path or UNC share.");
        if (string.IsNullOrWhiteSpace(fileName) || fileName.Contains("..") ||
            fileName.Contains('/') || fileName.Contains('\\') ||
            !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Invalid backup file name for off-host replication.");

        Directory.CreateDirectory(targetDirectory);
        var destination = Path.Combine(targetDirectory, fileName);
        var temp = Path.Combine(targetDirectory, $".{fileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            await using (var source = File.OpenRead(localPath))
            await using (var target = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await source.CopyToAsync(target, cancellationToken);
            var copiedHash = await ComputeSha256Async(temp, cancellationToken);
            var expectedHash = SHA256.HashData(encryptedBytes);
            if (!copiedHash.SequenceEqual(expectedHash))
                throw new IOException("Off-host backup copy failed SHA-256 verification.");
            File.Move(temp, destination, overwrite: true);
            return destination;
        }
        finally
        {
            if (File.Exists(temp))
            {
                try { File.Delete(temp); }
                catch (IOException) { /* best-effort temporary cleanup */ }
                catch (UnauthorizedAccessException) { /* best-effort temporary cleanup */ }
            }
        }
    }

    private static async Task<byte[]> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await SHA256.HashDataAsync(stream, cancellationToken);
    }
}
