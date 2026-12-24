using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

[Collection("Backup file protector")]
public sealed class ScheduledBackupServiceCoverageTests : IDisposable
{
    private readonly string _root;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly ScheduledBackupService _service;

    public ScheduledBackupServiceCoverageTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-scheduled-backup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(item => item.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AppDbContext(_options));
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        var backup = new BackupService(factory.Object, _audit.Object, NullLogger<BackupService>.Instance);
        _service = new ScheduledBackupService(
            factory.Object, backup, _audit.Object, NullLogger<ScheduledBackupService>.Instance);
        BackupFileProtector.Initialize("scheduled-backup-tests-secret");
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    [Fact]
    public async Task GetSettingsAsync_ReturnsDefaultsWhenNothingIsConfigured()
    {
        var settings = await _service.GetSettingsAsync();

        Assert.Equal("default", settings.Id);
        Assert.False(settings.Enabled);
        Assert.Empty(settings.Collections);
    }

    [Fact]
    public async Task ShouldRunAsync_ReturnsFalseWhenDisabledOrMisconfigured()
    {
        Assert.False(await _service.ShouldRunAsync());

        await SeedConfigurationAsync(enabled: false);
        Assert.False(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity => entity.ScheduledHour = 24);
        Assert.False(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity =>
        {
            entity.ScheduledHour = 0;
            entity.MaxBackupsToKeep = 0;
        });
        Assert.False(await _service.ShouldRunAsync());
    }

    [Fact]
    public async Task ShouldRunAsync_ReturnsTrueWhenEnabledAndNeverRun()
    {
        await SeedConfigurationAsync(enabled: true);

        Assert.True(await _service.ShouldRunAsync());
    }

    [Fact]
    public async Task ShouldRunAsync_ReturnsFalseWhenAlreadyRanToday()
    {
        await SeedConfigurationAsync(enabled: true, lastRun: DateTime.UtcNow);

        Assert.False(await _service.ShouldRunAsync());
    }

    [Fact]
    public async Task ShouldRunAsync_EvaluatesFrequencyWindows()
    {
        await SeedConfigurationAsync(enabled: true, frequency: "daily", hour: 0,
            lastRun: DateTime.UtcNow.Date.AddDays(-1));

        Assert.True(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity =>
        {
            entity.Frequency = "weekly";
            entity.DayOfWeek = ((int)DateTime.UtcNow.DayOfWeek + 1) % 7;
        });
        Assert.False(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity => entity.DayOfWeek = (int)DateTime.UtcNow.DayOfWeek);
        Assert.True(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity =>
        {
            entity.Frequency = "monthly";
            entity.DayOfMonth = DateTime.UtcNow.Day;
        });
        Assert.True(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity => entity.DayOfMonth = (DateTime.UtcNow.Day % 28) + 1);
        Assert.False(await _service.ShouldRunAsync());

        await UpdateConfigurationAsync(entity => entity.Frequency = "yearly");
        Assert.False(await _service.ShouldRunAsync());
    }

    [Fact]
    public async Task RunScheduledBackupAsync_SkipsWhenDisabledOrWithoutCollections()
    {
        await _service.RunScheduledBackupAsync(CreateEnvironment());

        await SeedConfigurationAsync(enabled: true, collections: Array.Empty<string>());
        await _service.RunScheduledBackupAsync(CreateEnvironment());

        await using var db = new AppDbContext(_options);
        Assert.Empty(await db.BackupJobs.ToListAsync());
    }

    [Fact]
    public async Task RunScheduledBackupAsync_CreatesProtectedArtifactAndJob()
    {
        await SeedConfigurationAsync(enabled: true, collections: new[] { "buildings" });
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Tower", BuildingNumber = "1" });
            await db.SaveChangesAsync();
        }

        await _service.RunScheduledBackupAsync(CreateEnvironment());

        var files = Directory.GetFiles(Path.Combine(_root, "Backups"), "scheduled-*.zip");
        Assert.Single(files);
        Assert.True(BackupFileProtector.IsProtected(await File.ReadAllBytesAsync(files[0])));

        await using var verify = new AppDbContext(_options);
        var artifact = await verify.BackupArtifacts.SingleAsync();
        Assert.Equal(Path.GetFileName(files[0]), artifact.StorageReference);
        Assert.Equal(new FileInfo(files[0]).Length, artifact.SizeBytes);
        var job = await verify.BackupJobs.SingleAsync();
        Assert.Equal((byte)1, job.Status);
        Assert.Equal(artifact.BackupArtifactId, job.BackupArtifactId);
        var configuration = await verify.BackupScheduleConfigurations.SingleAsync();
        Assert.Equal("success", configuration.LastRunStatus);
        Assert.NotNull(configuration.LastRunAtUtc);
        _audit.Verify(logger => logger.LogAsync("backup.scheduled_run", It.IsAny<string?>(),
            It.IsAny<string?>(), "system-scheduler", "system", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task RunScheduledBackupAsync_RotatesArtifactsBeyondRetention()
    {
        await SeedConfigurationAsync(enabled: true, collections: new[] { "buildings" }, keep: 2);
        var backupsFolder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(backupsFolder);
        await using (var db = new AppDbContext(_options))
        {
            for (var index = 0; index < 3; index++)
            {
                var name = $"scheduled-old-{index}.zip";
                await File.WriteAllBytesAsync(Path.Combine(backupsFolder, name), new byte[] { 1 });
                db.BackupArtifacts.Add(new BackupArtifactEntity
                {
                    BackupArtifactId = Guid.NewGuid(), StorageReference = name,
                    CreatedAtUtc = DateTime.UtcNow.AddDays(-5 + index)
                });
            }
            await db.SaveChangesAsync();
        }

        await _service.RunScheduledBackupAsync(CreateEnvironment());

        await using var verify = new AppDbContext(_options);
        Assert.Equal(2, await verify.BackupRetentionEvents.CountAsync());
        Assert.Single(Directory.GetFiles(backupsFolder, "scheduled-old-*.zip"));
    }

    [Fact]
    public async Task RunScheduledBackupAsync_RecordsFailureForUnknownCollections()
    {
        await SeedConfigurationAsync(enabled: true, collections: new[] { "not-a-collection" });

        await _service.RunScheduledBackupAsync(CreateEnvironment());

        await using var db = new AppDbContext(_options);
        var job = await db.BackupJobs.SingleAsync();
        Assert.Equal((byte)2, job.Status);
        Assert.Equal("scheduled-backup-failed", job.SafeErrorCode);
        var configuration = await db.BackupScheduleConfigurations.SingleAsync();
        Assert.Equal("failed", configuration.LastRunStatus);
        _audit.Verify(logger => logger.LogAsync("backup.scheduled_failed", It.IsAny<string?>(),
            It.IsAny<string?>(), "system-scheduler", "system", It.IsAny<object?>(), "critical"), Times.Once);
    }

    [Fact]
    public async Task GetHistoryAsync_MapsSuccessfulAndFailedJobs()
    {
        var artifactId = Guid.NewGuid();
        var fileName = "scheduled-history.zip";
        Directory.CreateDirectory(Path.Combine(_root, "Backups"));
        await File.WriteAllBytesAsync(Path.Combine(_root, "Backups", fileName), new byte[] { 1, 2 });
        await using (var db = new AppDbContext(_options))
        {
            db.BackupArtifacts.Add(new BackupArtifactEntity
            {
                BackupArtifactId = artifactId, StorageReference = fileName, SizeBytes = 2,
                CreatedAtUtc = DateTime.UtcNow
            });
            db.BackupJobs.Add(new BackupJobEntity
            {
                BackupJobId = Guid.NewGuid(), JobType = 1, Status = 1,
                StartedAtUtc = DateTime.UtcNow.AddMinutes(-2), CompletedAtUtc = DateTime.UtcNow.AddMinutes(-1),
                BackupArtifactId = artifactId,
                MetadataJson = JsonSerializer.Serialize(new
                {
                    Collections = new[] { "buildings" }, TotalDocuments = 3,
                    DurationSeconds = 1.5, Source = "scheduled"
                })
            });
            db.BackupJobs.Add(new BackupJobEntity
            {
                BackupJobId = Guid.NewGuid(), JobType = 1, Status = 2,
                StartedAtUtc = DateTime.UtcNow.AddMinutes(-4), CompletedAtUtc = DateTime.UtcNow.AddMinutes(-3),
                SafeErrorCode = "scheduled-backup-failed"
            });
            await db.SaveChangesAsync();
        }

        var history = await _service.GetHistoryAsync(CreateEnvironment());

        Assert.Equal(2, history.Count);
        var success = history.Single(item => item.Status == "success");
        Assert.Equal(fileName, success.FileName);
        Assert.Equal(2, success.FileSize);
        Assert.Equal(new[] { "buildings" }, success.Collections);
        Assert.Equal(3, success.TotalDocuments);
        Assert.Equal(1.5, success.DurationSeconds);
        Assert.True(success.FileExists);
        var failed = history.Single(item => item.Status == "failed");
        Assert.Equal("scheduled-backup-failed", failed.ErrorMessage);
        Assert.False(failed.FileExists);
        Assert.Empty(failed.Collections);
    }

    [Fact]
    public async Task GetBackupFilePathAsync_RejectsTraversalAndMissingFiles()
    {
        var backupsFolder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(backupsFolder);
        await File.WriteAllBytesAsync(Path.Combine(backupsFolder, "ok.zip"), new byte[] { 1 });
        var env = CreateEnvironment();

        Assert.Equal(Path.Combine(backupsFolder, "ok.zip"), await _service.GetBackupFilePathAsync(env, "ok.zip"));
        Assert.Null(await _service.GetBackupFilePathAsync(env, ""));
        Assert.Null(await _service.GetBackupFilePathAsync(env, "../ok.zip"));
        Assert.Null(await _service.GetBackupFilePathAsync(env, "folder/ok.zip"));
        Assert.Null(await _service.GetBackupFilePathAsync(env, "folder\\ok.zip"));
        Assert.Null(await _service.GetBackupFilePathAsync(env, "missing.zip"));
    }

    [Fact]
    public async Task DeleteBackupAsync_RemovesFileAndMarksArtifact()
    {
        var backupsFolder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(backupsFolder);
        var fileName = "scheduled-delete.zip";
        var path = Path.Combine(backupsFolder, fileName);
        await File.WriteAllBytesAsync(path, new byte[] { 1 });
        var artifactId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.BackupArtifacts.Add(new BackupArtifactEntity
            {
                BackupArtifactId = artifactId, StorageReference = fileName, CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        Assert.True(await _service.DeleteBackupAsync(CreateEnvironment(), fileName, "admin"));
        Assert.False(File.Exists(path));
        await using (var db = new AppDbContext(_options))
        {
            Assert.NotNull((await db.BackupArtifacts.SingleAsync()).RetainUntilUtc);
            Assert.Equal((byte)2, (await db.BackupRetentionEvents.SingleAsync()).EventType);
        }
        Assert.True(await _service.DeleteBackupAsync(CreateEnvironment(), fileName, "admin"));
    }

    [Fact]
    public void ListBackupFiles_ReturnsOnlyZipFiles()
    {
        var backupsFolder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(backupsFolder);
        File.WriteAllBytes(Path.Combine(backupsFolder, "a.zip"), new byte[] { 1 });
        File.WriteAllBytes(Path.Combine(backupsFolder, "b.zip"), new byte[] { 1, 2 });
        File.WriteAllText(Path.Combine(backupsFolder, "c.txt"), "ignored");

        var files = _service.ListBackupFiles(CreateEnvironment());

        Assert.Equal(2, files.Count);
        Assert.All(files, file => Assert.EndsWith(".zip", file.FileName));
        Assert.All(files, file => Assert.True(file.FileSize > 0));
    }

    [Fact]
    public void GetBackupsFolder_FallsBackToContentRoot()
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.WebRootPath).Returns((string)null!);
        env.SetupGet(item => item.ContentRootPath).Returns(_root);

        var folder = ScheduledBackupService.GetBackupsFolder(env.Object);

        Assert.Equal(Path.Combine(_root, "Backups"), folder);
        Assert.True(Directory.Exists(folder));
    }

    [Fact]
    public async Task SaveSettingsAsync_UpdatesTheExistingConfiguration()
    {
        await SeedConfigurationAsync(enabled: false);

        await _service.SaveSettingsAsync(new ScheduledBackupSettings
        {
            Enabled = true,
            Frequency = "MONTHLY",
            Hour = 6,
            DayOfMonth = 12,
            MaxBackupsToKeep = 4,
            Collections = new List<string> { "buildings", "persons" }
        }, "admin");

        await using var db = new AppDbContext(_options);
        var configuration = await db.BackupScheduleConfigurations.SingleAsync();
        Assert.True(configuration.IsEnabled);
        Assert.Equal("monthly", configuration.Frequency);
        Assert.Equal(6, configuration.ScheduledHour);
        Assert.Equal(12, configuration.DayOfMonth);
        Assert.Equal(4, configuration.MaxBackupsToKeep);
        Assert.Equal("admin", configuration.UpdatedByReference);
    }

    [Fact]
    public async Task SaveSettingsAsync_RequiresCollectionsWhenEnabled()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _service.SaveSettingsAsync(
            new ScheduledBackupSettings { Enabled = true, Collections = new List<string>() }, "admin"));
    }

    [Fact]
    public async Task RunScheduledBackupAsync_KeepsLocalBackupWhenOffHostReplicationFails()
    {
        // A regular file where the off-host directory should be makes Directory.CreateDirectory fail.
        var blocker = Path.Combine(_root, "offhost-file-not-a-directory");
        await File.WriteAllTextAsync(blocker, "blocker");
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            [OffHostBackupPublisher.ConfigKey] = blocker
        }).Build();
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(item => item.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AppDbContext(_options));
        var service = new ScheduledBackupService(
            factory.Object,
            new BackupService(factory.Object, _audit.Object, NullLogger<BackupService>.Instance),
            _audit.Object, NullLogger<ScheduledBackupService>.Instance, configuration);
        await SeedConfigurationAsync(enabled: true, collections: new[] { "buildings" });
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Tower", BuildingNumber = "1" });
            await db.SaveChangesAsync();
        }

        await service.RunScheduledBackupAsync(CreateEnvironment());

        var files = Directory.GetFiles(Path.Combine(_root, "Backups"), "scheduled-*.zip");
        Assert.Single(files);
        await using var verify = new AppDbContext(_options);
        var job = await verify.BackupJobs.SingleAsync();
        Assert.Equal((byte)1, job.Status);
        Assert.Contains("\"OffHostReplication\":\"failed\"", job.MetadataJson);
        Assert.Equal("success", (await verify.BackupScheduleConfigurations.SingleAsync()).LastRunStatus);
        _audit.Verify(item => item.LogAsync("backup.offhost_replication_failed", It.IsAny<string?>(),
            It.IsAny<string?>(), "system-scheduler", "system", It.IsAny<object?>(), "critical"), Times.Once);
    }

    private IWebHostEnvironment CreateEnvironment()
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.WebRootPath).Returns(Path.Combine(_root, "wwwroot"));
        env.SetupGet(item => item.ContentRootPath).Returns(_root);
        return env.Object;
    }

    private async Task SeedConfigurationAsync(
        bool enabled = true,
        string frequency = "daily",
        int hour = 0,
        IEnumerable<string>? collections = null,
        int keep = 5,
        DateTime? lastRun = null)
    {
        await using var db = new AppDbContext(_options);
        db.BackupScheduleConfigurations.Add(new BackupScheduleConfigurationEntity
        {
            ConfigurationId = Guid.NewGuid(),
            LegacySettingId = "default",
            IsEnabled = enabled,
            Frequency = frequency,
            ScheduledHour = hour,
            CollectionsJson = JsonSerializer.Serialize(collections ?? new[] { "buildings" }),
            MaxBackupsToKeep = keep,
            LastRunAtUtc = lastRun,
            ImportedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private async Task UpdateConfigurationAsync(Action<BackupScheduleConfigurationEntity> update)
    {
        await using var db = new AppDbContext(_options);
        var entity = await db.BackupScheduleConfigurations.SingleAsync();
        update(entity);
        await db.SaveChangesAsync();
    }
}
