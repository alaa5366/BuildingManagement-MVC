using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class DvrServiceTests
{
    private const string BuildingId = "building-1";
    private const string ValidHost = "192.168.1.50";
    private const int ValidPort = 554;

    [Fact]
    public async Task GetBuildingSummaryAsync_ReturnsNullForUnknownBuilding()
    {
        var service = CreateService(CreateFactory());

        Assert.Null(await service.GetBuildingSummaryAsync("missing"));
    }

    [Fact]
    public async Task GetBuildingSummaryAsync_CountsOnlyOpenApartments()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = "a1", IsClosed = false });
            db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = "a2", IsClosed = true });
            db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = "a3", IsClosed = false });
            await db.SaveChangesAsync();
        }

        var summary = await CreateService(factory).GetBuildingSummaryAsync(BuildingId);

        Assert.NotNull(summary);
        Assert.Equal(BuildingId, summary!.Id);
        Assert.Equal("Tower", summary.Name);
        Assert.Equal("B-1", summary.BuildingNumber);
        Assert.Equal(2, summary.ApartmentsCount);
    }

    [Fact]
    public async Task GetBuildingSummariesAsync_ReturnsEveryBuildingOrderedByNumber()
    {
        var factory = CreateFactory();
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.Buildings.Add(new BuildingEntity { Id = "b2", Name = "Second", BuildingNumber = "2" });
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "First", BuildingNumber = "1" });
            await db.SaveChangesAsync();
        }

        var summaries = await CreateService(factory).GetBuildingSummariesAsync();

        Assert.Equal(new[] { "b1", "b2" }, summaries.Select(item => item.Id));
    }

    [Fact]
    public async Task CreateAsync_PersistsDeviceSecretReferenceAndProvisioningOperation()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);
        var service = CreateService(factory);

        var deviceId = await service.CreateAsync(BuildingId, "  Gate DVR  ", ValidHost, ValidPort,
            " Hikvision ", " admin ", "secret-pass");

        await using var db = await factory.CreateDbContextAsync();
        var device = await db.MediaDevices.SingleAsync();
        Assert.Equal(deviceId, device.MediaDeviceId.ToString("N"));
        Assert.Equal("Gate DVR", device.Name);
        Assert.Equal("Hikvision", device.Brand);
        Assert.Equal("admin", device.Username);
        Assert.True(device.IsActive);

        var reference = await db.MediaCredentialReferences.SingleAsync();
        Assert.Equal(deviceId, reference.DvrLegacyId);
        Assert.Equal("ProtectedIntegrationSecrets", reference.VaultProvider);

        var secret = await db.ProtectedIntegrationSecrets.SingleAsync();
        Assert.Equal(reference.VaultSecretReference, secret.SecretId.ToString("D"));
        Assert.Equal("media-dvr", secret.Provider);
        Assert.Equal("Password", secret.SecretName);

        var operation = await db.MediaProvisioningOperations.SingleAsync();
        Assert.Equal(deviceId, operation.DvrLegacyId);
        Assert.Equal((byte)1, operation.OperationType);
    }

    [Fact]
    public async Task CreateAsync_AppliesDefaultsForBlankFields()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);

        await CreateService(factory).CreateAsync(BuildingId, " ", ValidHost, ValidPort, null, null, null);

        await using var db = await factory.CreateDbContextAsync();
        var device = await db.MediaDevices.SingleAsync();
        Assert.Equal("DVR", device.Name);
        Assert.Equal("Other", device.Brand);
        Assert.Equal("", device.Username);
    }

    [Fact]
    public async Task CreateAsync_RejectsUnknownBuilding()
    {
        var service = CreateService(CreateFactory());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync("missing", "DVR", ValidHost, ValidPort, null, null, null));

        Assert.Equal("building-not-found", error.Message);
    }

    [Theory]
    [InlineData("8.8.8.8", 554)]
    [InlineData("127.0.0.1", 554)]
    [InlineData(ValidHost, 0)]
    [InlineData(ValidHost, 70000)]
    [InlineData("not-an-ip", 554)]
    public async Task CreateAsync_RejectsEndpointsOutsideThePrivateNetworkPolicy(string host, int port)
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateService(factory).CreateAsync(BuildingId, "DVR", host, port, null, null, null));
    }

    [Fact]
    public async Task CreateAsync_RejectsDuplicateEndpointInTheSameBuilding()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);
        var service = CreateService(factory);
        await service.CreateAsync(BuildingId, "DVR", ValidHost, ValidPort, null, null, null);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreateAsync(BuildingId, "DVR 2", ValidHost, ValidPort, null, null, null));

        Assert.Equal("media-device-already-exists", error.Message);
    }

    [Fact]
    public async Task GetByBuildingAsync_MapsChannelsOrderedByChannelNumber()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (2, "two"), (1, "one") });

        var devices = await CreateService(factory).GetByBuildingAsync(BuildingId);

        var device = Assert.Single(devices);
        Assert.Equal(deviceId, device.Id);
        Assert.Equal(new[] { 1, 2 }, device.Cameras.Select(camera => camera.Channel));
        Assert.Equal(new[] { "one", "two" }, device.Cameras.Select(camera => camera.Name));
    }

    [Fact]
    public async Task GetByIdAsync_HandlesInvalidMissingAndExistingIds()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "one") });
        var service = CreateService(factory);

        Assert.Null(await service.GetByIdAsync("not-a-guid"));
        Assert.Null(await service.GetByIdAsync(Guid.NewGuid().ToString("N")));
        var device = await service.GetByIdAsync(deviceId);
        Assert.NotNull(device);
        Assert.Equal(deviceId, device!.Id);
        Assert.Single(device.Cameras);
    }

    [Fact]
    public async Task GetCameraAsync_ReturnsCameraAndParentDevice()
    {
        var factory = CreateFactory();
        await SeedDeviceAsync(factory, channels: new[] { (3, "Lobby") });
        Guid channelId;
        await using (var db = await factory.CreateDbContextAsync())
        {
            channelId = (await db.MediaDeviceChannels.SingleAsync()).ChannelId;
        }

        var result = await CreateService(factory).GetCameraAsync(channelId.ToString("N"));

        Assert.NotNull(result);
        Assert.Equal("Lobby", result!.Value.Camera.Name);
        Assert.Equal(3, result.Value.Camera.Channel);
        Assert.Equal(result.Value.Camera.DvrId, result.Value.Device.Id);
    }

    [Fact]
    public async Task GetCameraAsync_ReturnsNullForInvalidOrUnknownIds()
    {
        var service = CreateService(CreateFactory());

        Assert.Null(await service.GetCameraAsync("nope"));
        Assert.Null(await service.GetCameraAsync(Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public async Task UpdateAsync_UpdatesDeviceFields()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        var service = CreateService(factory);

        await service.UpdateAsync(deviceId, " New name ", "10.0.0.9", 8554, " Dahua ", " operator ", null, false);

        await using var db = await factory.CreateDbContextAsync();
        var device = await db.MediaDevices.SingleAsync();
        Assert.Equal("New name", device.Name);
        Assert.Equal("10.0.0.9", device.HostAddress);
        Assert.Equal(8554, device.Port);
        Assert.Equal("Dahua", device.Brand);
        Assert.Equal("operator", device.Username);
        Assert.False(device.IsActive);
        Assert.NotNull(device.UpdatedAtUtc);
    }

    [Fact]
    public async Task UpdateAsync_RotatesAnExistingCredential()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);
        var service = CreateService(factory);
        var deviceId = await service.CreateAsync(BuildingId, "DVR", ValidHost, ValidPort, null, null, "old-pass");

        await service.UpdateAsync(deviceId, "DVR", ValidHost, ValidPort, null, null, "new-pass", true);

        await using var db = await factory.CreateDbContextAsync();
        var reference = await db.MediaCredentialReferences.SingleAsync();
        Assert.NotNull(reference.RotatedAtUtc);
        var secret = await db.ProtectedIntegrationSecrets.SingleAsync();
        Assert.NotNull(secret.RotatedAtUtc);
        Assert.Null(secret.RevokedAtUtc);
        Assert.Equal("new-pass", await service.GetDecryptedPasswordAsync(deviceId));
    }

    [Fact]
    public async Task UpdateAsync_CreatesCredentialWhenTheDeviceHasNoReference()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        var service = CreateService(factory);

        await service.UpdateAsync(deviceId, "DVR", ValidHost, ValidPort, null, null, "fresh-pass", true);

        await using var db = await factory.CreateDbContextAsync();
        var reference = await db.MediaCredentialReferences.SingleAsync();
        Assert.Equal(deviceId, reference.DvrLegacyId);
        Assert.Equal(BuildingId, reference.BuildingId);
        Assert.Equal("fresh-pass", await service.GetDecryptedPasswordAsync(deviceId));
    }

    [Fact]
    public async Task UpdateAsync_RejectsInvalidInputs()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.UpdateAsync("not-a-guid", "DVR", ValidHost, ValidPort, null, null, null, true));
        await Assert.ThrowsAsync<KeyNotFoundException>(() =>
            service.UpdateAsync(Guid.NewGuid().ToString("N"), "DVR", ValidHost, ValidPort, null, null, null, true));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.UpdateAsync(deviceId, "DVR", "8.8.8.8", ValidPort, null, null, null, true));
    }

    [Fact]
    public async Task UpdateAsync_RejectsCorruptCredentialReferences()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        await using (var db = await factory.CreateDbContextAsync())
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

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(factory).UpdateAsync(deviceId, "DVR", ValidHost, ValidPort, null, null, "x", true));
        Assert.Equal("Media credential reference is invalid.", error.Message);
    }

    [Fact]
    public async Task UpdateAsync_RejectsReferenceWithoutSecret()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                BuildingId = BuildingId,
                DvrLegacyId = deviceId,
                VaultSecretReference = Guid.NewGuid().ToString("D")
            });
            await db.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(factory).UpdateAsync(deviceId, "DVR", ValidHost, ValidPort, null, null, "x", true));
        Assert.Equal("Media secret is missing.", error.Message);
    }

    [Fact]
    public async Task DeleteAsync_RevokesTheWholeMediaGraph()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "cam") });
        Guid secretId;
        Guid channelId;
        await using (var db = await factory.CreateDbContextAsync())
        {
            secretId = Guid.NewGuid();
            channelId = (await db.MediaDeviceChannels.SingleAsync()).ChannelId;
            db.ProtectedIntegrationSecrets.Add(new ProtectedIntegrationSecretEntity
            {
                SecretId = secretId,
                ScopeType = 1,
                ScopeReference = deviceId,
                Provider = "media-dvr",
                SecretName = "Password",
                Ciphertext = Encoding.UTF8.GetBytes("gcm1:value"),
                CreatedAtUtc = DateTime.UtcNow
            });
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                BuildingId = BuildingId,
                DvrLegacyId = deviceId,
                VaultSecretReference = secretId.ToString("D")
            });
            db.MediaAccessSessions.Add(new MediaAccessSessionEntity
            {
                MediaAccessSessionId = Guid.NewGuid(),
                CameraLegacyId = channelId.ToString("N"),
                SessionReference = "session",
                IssuedAtUtc = DateTime.UtcNow.AddMinutes(-5),
                ExpiresAtUtc = DateTime.UtcNow.AddMinutes(10)
            });
            await db.SaveChangesAsync();
        }

        await CreateService(factory).DeleteAsync(deviceId);

        await using var verify = await factory.CreateDbContextAsync();
        Assert.False((await verify.MediaDevices.SingleAsync()).IsActive);
        Assert.NotNull((await verify.MediaCredentialReferences.SingleAsync()).RevokedAtUtc);
        Assert.NotNull((await verify.ProtectedIntegrationSecrets.SingleAsync()).RevokedAtUtc);
        Assert.NotNull((await verify.MediaAccessSessions.SingleAsync()).RevokedAtUtc);
        Assert.False((await verify.MediaDeviceChannels.SingleAsync()).IsActive);
        Assert.Equal((byte)2, (await verify.MediaProvisioningOperations.SingleAsync()).OperationType);
    }

    [Fact]
    public async Task DeleteAsync_IgnoresInvalidOrUnknownIds()
    {
        var service = CreateService(CreateFactory());

        await service.DeleteAsync("not-a-guid");
        await service.DeleteAsync(Guid.NewGuid().ToString("N"));
    }

    [Fact]
    public async Task AddCameraAsync_CreatesChannelWithDefaults()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);

        var channelId = await CreateService(factory).AddCameraAsync(deviceId, " ", 7, " Streaming/Channels/701 ");

        await using var db = await factory.CreateDbContextAsync();
        var channel = await db.MediaDeviceChannels.SingleAsync();
        Assert.Equal(channelId, channel.ChannelId.ToString("N"));
        Assert.Equal("Camera 7", channel.Name);
        Assert.Equal("Streaming/Channels/701", channel.RtspPath);
        Assert.Equal(BuildingId, channel.BuildingId);
        Assert.True(channel.IsActive);
    }

    [Theory]
    [InlineData(0, "ok/path")]
    [InlineData(257, "ok/path")]
    [InlineData(1, "../etc/passwd")]
    [InlineData(1, "rtsp://host/stream")]
    [InlineData(1, "bad\\path")]
    [InlineData(1, "line\nbreak")]
    public async Task AddCameraAsync_RejectsInvalidChannelOrRtspPath(int channel, string rtspPath)
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            CreateService(factory).AddCameraAsync(deviceId, "cam", channel, rtspPath));
    }

    [Fact]
    public async Task AddCameraAsync_RejectsUnknownOrInactiveDevice()
    {
        var factory = CreateFactory();
        var inactiveId = await SeedDeviceAsync(factory, isActive: false);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AddCameraAsync("nope", "cam", 1, ""));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AddCameraAsync(Guid.NewGuid().ToString("N"), "cam", 1, ""));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.AddCameraAsync(inactiveId, "cam", 1, ""));
    }

    [Fact]
    public async Task UpdateCameraAsync_UpdatesFieldsAndRevokesSessionsWhenDeactivated()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "old") });
        Guid channelId;
        await using (var db = await factory.CreateDbContextAsync())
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

        var updated = await CreateService(factory).UpdateCameraAsync(
            channelId.ToString("N"), deviceId, "renamed", 5, "new/path", false);

        Assert.True(updated);
        await using var verify = await factory.CreateDbContextAsync();
        var channel = await verify.MediaDeviceChannels.SingleAsync();
        Assert.Equal("renamed", channel.Name);
        Assert.Equal(5, channel.ChannelNumber);
        Assert.Equal("new/path", channel.RtspPath);
        Assert.False(channel.IsActive);
        Assert.NotNull((await verify.MediaAccessSessions.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task UpdateCameraAsync_RejectsDuplicateChannelNumber()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "one"), (2, "two") });
        Guid secondId;
        await using (var db = await factory.CreateDbContextAsync())
        {
            secondId = (await db.MediaDeviceChannels.SingleAsync(item => item.ChannelNumber == 2)).ChannelId;
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            CreateService(factory).UpdateCameraAsync(secondId.ToString("N"), deviceId, "two", 1, "", true));
        Assert.Equal("camera-channel-already-exists", error.Message);
    }

    [Fact]
    public async Task UpdateCameraAsync_ReturnsFalseForUnknownEntriesAndThrowsForInvalidData()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "one") });
        var service = CreateService(factory);

        Assert.False(await service.UpdateCameraAsync("nope", deviceId, "x", 1, "", true));
        Assert.False(await service.UpdateCameraAsync(Guid.NewGuid().ToString("N"), deviceId, "x", 1, "", true));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.UpdateCameraAsync(Guid.NewGuid().ToString("N"), deviceId, "x", 0, "", true));
    }

    [Fact]
    public async Task DeleteCameraAsync_DeactivatesChannelAndRevokesSessions()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory, channels: new[] { (1, "one") });
        Guid channelId;
        await using (var db = await factory.CreateDbContextAsync())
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

        var deleted = await CreateService(factory).DeleteCameraAsync(channelId.ToString("N"), deviceId);

        Assert.True(deleted);
        await using var verify = await factory.CreateDbContextAsync();
        Assert.False((await verify.MediaDeviceChannels.SingleAsync()).IsActive);
        Assert.NotNull((await verify.MediaAccessSessions.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task DeleteCameraAsync_ReturnsFalseWhenNothingMatches()
    {
        var factory = CreateFactory();
        var deviceId = await SeedDeviceAsync(factory);
        var service = CreateService(factory);

        Assert.False(await service.DeleteCameraAsync("nope", deviceId));
        Assert.False(await service.DeleteCameraAsync(Guid.NewGuid().ToString("N"), deviceId));
    }

    [Fact]
    public async Task GetDecryptedPasswordAsync_RoundTripsTheStoredSecret()
    {
        var factory = CreateFactory();
        await SeedBuildingAsync(factory);
        var service = CreateService(factory);
        var deviceId = await service.CreateAsync(BuildingId, "DVR", ValidHost, ValidPort, null, null, "p@ss");

        Assert.Equal("p@ss", await service.GetDecryptedPasswordAsync(deviceId));
    }

    [Fact]
    public async Task GetDecryptedPasswordAsync_ThrowsForMissingOrCorruptReferences()
    {
        var factory = CreateFactory();
        var service = CreateService(factory);
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetDecryptedPasswordAsync("missing"));

        await using (var db = await factory.CreateDbContextAsync())
        {
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                DvrLegacyId = "corrupt",
                VaultSecretReference = "not-a-guid"
            });
            db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
            {
                CredentialReferenceId = Guid.NewGuid(),
                DvrLegacyId = "orphan",
                VaultSecretReference = Guid.NewGuid().ToString("D")
            });
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetDecryptedPasswordAsync("corrupt"));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => service.GetDecryptedPasswordAsync("orphan"));
    }

    [Fact]
    public async Task SyncAllToSqlAsync_ReturnsAnEmptyReport()
    {
        var report = await CreateService(CreateFactory()).SyncAllToSqlAsync();

        Assert.Equal(TimeSpan.Zero, report.Elapsed);
        Assert.Equal(0, report.DvrsTotal);
        Assert.Equal(0, report.CamerasTotal);
        Assert.Empty(report.Errors);
    }

    private static DvrService CreateService(IDbContextFactory<AppDbContext> factory) =>
        new(factory, CreateEncryption(), NullLogger<DvrService>.Instance);

    private static IEncryptionService CreateEncryption() =>
        new AesEncryptionService(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Encryption:SecretKey"] = "dvr-tests-secret-key" })
            .Build());

    private static async Task SeedBuildingAsync(IDbContextFactory<AppDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "B-1" });
        await db.SaveChangesAsync();
    }

    private static async Task<string> SeedDeviceAsync(
        IDbContextFactory<AppDbContext> factory,
        bool isActive = true,
        (int Number, string Name)[]? channels = null)
    {
        var deviceId = Guid.NewGuid();
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Buildings.AnyAsync(item => item.Id == BuildingId))
            db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "B-1" });
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId,
            BuildingId = BuildingId,
            Name = "DVR",
            HostAddress = ValidHost,
            Port = ValidPort,
            Brand = "Hikvision",
            Username = "admin",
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
                RtspPath = $"Streaming/Channels/{number}01",
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        return deviceId.ToString("N");
    }

    private static IDbContextFactory<AppDbContext> CreateFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new TestDbContextFactory(options);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
