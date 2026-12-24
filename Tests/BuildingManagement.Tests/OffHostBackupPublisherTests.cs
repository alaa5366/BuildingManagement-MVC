using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;

namespace BuildingManagement.Tests;

/// <summary>Covers off-host replication of encrypted backups (finding PR8).</summary>
public sealed class OffHostBackupPublisherTests
{
    public OffHostBackupPublisherTests() => BackupFileProtector.Initialize("offhost-test-secret");

    [Fact]
    public async Task PublishAsync_CopiesEncryptedArchiveAndVerifiesDigest()
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-offhost-" + Guid.NewGuid().ToString("N"));
        var localDir = Path.Combine(root, "local");
        var remoteDir = Path.Combine(root, "remote");
        Directory.CreateDirectory(localDir);
        try
        {
            var payload = new byte[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 };
            var encrypted = BackupFileProtector.Protect(payload);
            var localPath = Path.Combine(localDir, "scheduled-2026-12-24.zip");
            await File.WriteAllBytesAsync(localPath, encrypted);
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [OffHostBackupPublisher.ConfigKey] = remoteDir })
                .Build();

            var destination = await OffHostBackupPublisher.PublishAsync(config, localPath,
                Path.GetFileName(localPath), encrypted);

            Assert.Equal(Path.Combine(remoteDir, Path.GetFileName(localPath)), destination);
            Assert.Equal(encrypted, await File.ReadAllBytesAsync(destination!));
            Assert.Empty(Directory.GetFiles(remoteDir, "*.tmp"));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public async Task PublishAsync_WithoutConfigurationIsNoOpAndRejectsBadPaths()
    {
        var local = Path.Combine(Path.GetTempPath(), "bm-local-" + Guid.NewGuid().ToString("N") + ".zip");
        await File.WriteAllBytesAsync(local, [1, 2, 3]);
        try
        {
            var config = new ConfigurationBuilder().Build();
            Assert.Null(await OffHostBackupPublisher.PublishAsync(config, local, "scheduled.zip", [1, 2, 3]));

            var relative = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [OffHostBackupPublisher.ConfigKey] = "relative" })
                .Build();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                OffHostBackupPublisher.PublishAsync(relative, local, "scheduled.zip", [1, 2, 3]));

            var absolute = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [OffHostBackupPublisher.ConfigKey] = Path.GetTempPath() })
                .Build();
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                OffHostBackupPublisher.PublishAsync(absolute, local, "../escape.zip", [1, 2, 3]));
        }
        finally
        {
            if (File.Exists(local)) File.Delete(local);
        }
    }
}
