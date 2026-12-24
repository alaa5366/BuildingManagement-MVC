using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for <see cref="DvrService"/> edge cases not exercised by the base
/// suite: orphaned camera channels, apartment-count projections, revoked credential
/// references/secrets, blank credential rotation input, and channel boundaries.
/// </summary>
public sealed class DvrServiceCoverageS21Tests
{
    private const string BuildingId = "building-1";
    private const string ValidHost = "192.168.1.50";
    private const int ValidPort = 554;

    private readonly DbContextOptions<AppDbContext> _options;

    public DvrServiceCoverageS21Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task GetCameraAsync_WhenTheParentDeviceIsMissing_ReturnsNull()
    {
        var channelId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
            {
                ChannelId = channelId,
                MediaDeviceId = Guid.NewGuid(),
                BuildingId = BuildingId,
                Name = "Orphan",
                ChannelNumber = 1,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        Assert.Null(await CreateService().GetCameraAsync(channelId.ToString("N")));
    }

    [Fact]
    public async Task GetBuildingSummariesAsync_ProjectsTheOpenApartmentCountPerBuilding()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "First", BuildingNumber = "1" });
            db.Buildings.Add(new BuildingEntity { Id = "b2", Name = "Second", BuildingNumber = "2" });
            db.Apartments.Add(new ApartmentEntity { Id = "a1", BuildingId = "b1", IsClosed = false });
            db.Apartments.Add(new ApartmentEntity { Id = "a2", BuildingId = "b1", IsClosed = true });
            db.Apartments.Add(new ApartmentEntity { Id = "a3", BuildingId = "b1", IsClosed = false });
            await db.SaveChangesAsync();
        }

        var summaries = await CreateService().GetBuildingSummariesAsync();

        Assert.Equal(2, summaries.Single(item => item.Id == "b1").ApartmentsCount);
        Assert.Equal(0, summaries.Single(item => item.Id == "b2").ApartmentsCount);
    }

    [Fact]
    public async Task DeleteAsync_WithAnUnparseableSecretReference_RevokesTheReferenceOnly()
    {
        var deviceId = await SeedDeviceAsync();
        await using (var db = new AppDbContext(_options))
        {
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                BuildingId = BuildingId,
                DvrLegacyId = deviceId,
                VaultSecretReference = "not-a-guid"
            });
            await db.SaveChangesAsync();
        }

        await CreateService().DeleteAsync(deviceId);

        await using var verify = new AppDbContext(_options);
        Assert.NotNull((await verify.MediaCredentialReferences.SingleAsync()).RevokedAtUtc);
        Assert.Empty(await verify.ProtectedIntegrationSecrets.ToListAsync());
    }

    [Fact]
    public async Task DeleteAsync_LeavesSessionsOfOtherCamerasUntouched()
    {
        var deviceId = await SeedDeviceAsync(channels: new[] { (1, "one") });
        Guid channelId;
        await using (var db = new AppDbContext(_options))
        {
            channelId = (await db.MediaDeviceChannels.SingleAsync()).ChannelId;
            db.MediaAccessSessions.Add(new MediaAccessSessionEntity
            {
                MediaAccessSessionId = Guid.NewGuid(),
                CameraLegacyId = channelId.ToString("N"),
                SessionReference = "device-session",
                IssuedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            });
            db.MediaAccessSessions.Add(new MediaAccessSessionEntity
            {
                MediaAccessSessionId = Guid.NewGuid(),
                CameraLegacyId = Guid.NewGuid().ToString("N"),
                SessionReference = "other-session",
                IssuedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            });
            await db.SaveChangesAsync();
        }

        await CreateService().DeleteAsync(deviceId);

        await using var verify = new AppDbContext(_options);
        var sessions = await verify.MediaAccessSessions.ToListAsync();
        Assert.NotNull(sessions.Single(item => item.SessionReference == "device-session").RevokedAtUtc);
        Assert.Null(sessions.Single(item => item.SessionReference == "other-session").RevokedAtUtc);
    }

    [Fact]
    public async Task GetDecryptedPasswordAsync_RejectsRevokedReferencesAndSecrets()
    {
        var activeSecretId = Guid.NewGuid();
        var revokedSecretId = Guid.NewGuid();
        await using (var db = new AppDbContext(_options))
        {
            db.ProtectedIntegrationSecrets.Add(new ProtectedIntegrationSecretEntity
            {
                SecretId = activeSecretId,
                Provider = "media-dvr",
                SecretName = "Password",
                Ciphertext = Encoding.UTF8.GetBytes(CreateEncryption().Encrypt("secret")),
                CreatedAtUtc = DateTime.UtcNow
            });
            db.ProtectedIntegrationSecrets.Add(new ProtectedIntegrationSecretEntity
            {
                SecretId = revokedSecretId,
                Provider = "media-dvr",
                SecretName = "Password",
                Ciphertext = Encoding.UTF8.GetBytes(CreateEncryption().Encrypt("secret")),
                CreatedAtUtc = DateTime.UtcNow,
                RevokedAtUtc = DateTime.UtcNow
            });
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                DvrLegacyId = "revoked-reference",
                VaultSecretReference = activeSecretId.ToString("D"),
                RevokedAtUtc = DateTime.UtcNow
            });
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                DvrLegacyId = "revoked-secret",
                VaultSecretReference = revokedSecretId.ToString("D")
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService();
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetDecryptedPasswordAsync("revoked-reference"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetDecryptedPasswordAsync("revoked-secret"));
    }

    [Fact]
    public async Task UpdateAsync_WithABlankPassword_KeepsTheExistingSecret()
    {
        await SeedBuildingAsync();
        var service = CreateService();
        var deviceId = await service.CreateAsync(BuildingId, "DVR", ValidHost, ValidPort, null, null, "initial");

        await service.UpdateAsync(deviceId, "DVR", ValidHost, ValidPort, null, null, "", true);

        await using var db = new AppDbContext(_options);
        Assert.Null((await db.MediaCredentialReferences.SingleAsync()).RotatedAtUtc);
        Assert.Equal("initial", await service.GetDecryptedPasswordAsync(deviceId));
    }

    [Fact]
    public async Task AddCameraAsync_AcceptsTheMaximumChannelNumber()
    {
        var deviceId = await SeedDeviceAsync();

        var channelId = await CreateService().AddCameraAsync(deviceId, "Edge", 256, "");

        await using var db = new AppDbContext(_options);
        var channel = await db.MediaDeviceChannels.SingleAsync();
        Assert.Equal(channelId, channel.ChannelId.ToString("N"));
        Assert.Equal(256, channel.ChannelNumber);
        Assert.Equal("", channel.RtspPath);
    }

    [Fact]
    public async Task UpdateCameraAsync_WithABlankName_UsesTheDefaultAndKeepsSessionsActive()
    {
        var deviceId = await SeedDeviceAsync(channels: new[] { (1, "one") });
        Guid channelId;
        await using (var db = new AppDbContext(_options))
        {
            channelId = (await db.MediaDeviceChannels.SingleAsync()).ChannelId;
            db.MediaAccessSessions.Add(new MediaAccessSessionEntity
            {
                MediaAccessSessionId = Guid.NewGuid(),
                CameraLegacyId = channelId.ToString("N"),
                SessionReference = "session",
                IssuedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            });
            await db.SaveChangesAsync();
        }

        Assert.True(await CreateService().UpdateCameraAsync(
            channelId.ToString("N"), deviceId, "  ", 4, "path/one", true));

        await using var verify = new AppDbContext(_options);
        var channel = await verify.MediaDeviceChannels.SingleAsync();
        Assert.Equal("Camera 4", channel.Name);
        Assert.Equal(4, channel.ChannelNumber);
        Assert.Null((await verify.MediaAccessSessions.SingleAsync()).RevokedAtUtc);
    }

    private DvrService CreateService() =>
        new(new TestDbContextFactory(_options), CreateEncryption(), NullLogger<DvrService>.Instance);

    private static AesEncryptionService CreateEncryption() =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "dvr-service-coverage-s21-key"
            })
            .Build());

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    private async Task<string> SeedDeviceAsync(bool isActive = true, (int Number, string Name)[]? channels = null)
    {
        var deviceId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId,
            BuildingId = BuildingId,
            Name = "DVR",
            HostAddress = ValidHost,
            Port = ValidPort,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        });
        foreach (var (number, name) in channels ?? Array.Empty<(int, string)>())
        {
            db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
            {
                ChannelId = Guid.NewGuid(),
                MediaDeviceId = deviceId,
                BuildingId = BuildingId,
                Name = name,
                ChannelNumber = number,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        return deviceId.ToString("N");
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
