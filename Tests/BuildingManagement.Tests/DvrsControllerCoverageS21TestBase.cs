using System.Security.Claims;
using System.Text;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared fixture for the S21 DVR controller coverage tests: an isolated in-memory
/// database, a real <see cref="DvrService"/>, and a fake MediaMTX HTTP endpoint so
/// the controller media-reconciliation paths run without a media server.
/// </summary>
public abstract class DvrsControllerCoverageS21TestBase
{
    /// <summary>The building used by the seeded DVR devices.</summary>
    protected const string BuildingId = "building-1";

    private const string EncryptionKey = "dvrs-coverage-s21-secret-key";

    /// <summary>In-memory database options shared by the service and the assertions.</summary>
    protected DbContextOptions<AppDbContext> Options { get; }

    /// <summary>The DVR service used by the controllers under test.</summary>
    protected DvrService Dvrs { get; }

    /// <summary>Fake MediaMTX endpoint that records every outgoing request.</summary>
    protected RecordingHandler Media { get; } = new();

    /// <summary>Configuration containing the fake MediaMTX API address.</summary>
    protected IConfiguration Configuration { get; }

    protected DvrsControllerCoverageS21TestBase()
    {
        Options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        Dvrs = new DvrService(new TestDbContextFactory(Options), CreateEncryption(), NullLogger<DvrService>.Instance);
        Configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MediaMtx:ApiUrl"] = "http://mediamtx.test/"
            })
            .Build();
    }

    /// <summary>Creates a controller for a caller with the given role and building claim.</summary>
    protected DvrsController CreateController(string role, string? buildingId = BuildingId)
    {
        var controller = new DvrsController(
            Dvrs,
            new MediaMtxService(
                new HttpClient(Media, disposeHandler: false), Configuration, NullLogger<MediaMtxService>.Instance),
            NullLogger<DvrsController>.Instance);

        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    /// <summary>Seeds a building row.</summary>
    protected async Task SeedBuildingAsync(string id = BuildingId)
    {
        await using var db = new AppDbContext(Options);
        db.Buildings.Add(new BuildingEntity { Id = id, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    /// <summary>Seeds a DVR device, optionally with a building row and an encrypted credential.</summary>
    protected async Task<Guid> SeedDeviceAsync(
        string buildingId = BuildingId,
        bool isActive = true,
        bool withBuilding = true,
        bool withCredential = true,
        string password = "dvr-pass")
    {
        var deviceId = Guid.NewGuid();
        await using var db = new AppDbContext(Options);
        if (withBuilding && !await db.Buildings.AnyAsync(item => item.Id == buildingId))
            db.Buildings.Add(new BuildingEntity { Id = buildingId, Name = "Tower", BuildingNumber = "1" });
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId,
            BuildingId = buildingId,
            Name = "DVR",
            HostAddress = "192.168.1.50",
            Port = 554,
            Brand = "Hikvision",
            Username = "admin",
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        });
        if (withCredential) AddCredential(db, buildingId, deviceId.ToString("N"), password);
        await db.SaveChangesAsync();
        return deviceId;
    }

    /// <summary>Seeds a camera channel on an existing DVR device.</summary>
    protected async Task<Guid> SeedCameraAsync(
        Guid deviceId,
        int channel = 1,
        bool isActive = true,
        string name = "Lobby",
        string rtspPath = "Streaming/Channels/101")
    {
        var channelId = Guid.NewGuid();
        await using var db = new AppDbContext(Options);
        var buildingId = await db.MediaDevices
            .Where(item => item.MediaDeviceId == deviceId)
            .Select(item => item.BuildingId)
            .SingleAsync();
        db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
        {
            ChannelId = channelId,
            MediaDeviceId = deviceId,
            BuildingId = buildingId,
            Name = name,
            ChannelNumber = channel,
            RtspPath = rtspPath,
            IsActive = isActive,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return channelId;
    }

    private static void AddCredential(AppDbContext db, string buildingId, string deviceReference, string password)
    {
        var secretId = Guid.NewGuid();
        db.ProtectedIntegrationSecrets.Add(new ProtectedIntegrationSecretEntity
        {
            SecretId = secretId,
            ScopeType = 1,
            ScopeReference = deviceReference,
            Provider = "media-dvr",
            SecretName = "Password",
            Ciphertext = Encoding.UTF8.GetBytes(CreateEncryption().Encrypt(password)),
            KeyVersion = "application-secret-v1",
            CreatedAtUtc = DateTime.UtcNow
        });
        db.MediaCredentialReferences.Add(new MediaCredentialReferenceEntity
        {
            CredentialReferenceId = Guid.NewGuid(),
            BuildingId = buildingId,
            DvrLegacyId = deviceReference,
            VaultProvider = "ProtectedIntegrationSecrets",
            VaultSecretReference = secretId.ToString("D"),
            KeyVersion = "application-secret-v1",
            CreatedAtUtc = DateTime.UtcNow
        });
    }

    private static AesEncryptionService CreateEncryption() =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = EncryptionKey
            })
            .Build());

    /// <summary>HTTP handler that records requests and answers through <see cref="Responder"/>.</summary>
    protected sealed class RecordingHandler : HttpMessageHandler
    {
        /// <summary>Produces the response for each request; defaults to HTTP 200.</summary>
        public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } =
            _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK);

        /// <summary>Recorded "METHOD /absolute/path" entries.</summary>
        public List<string> Calls { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add($"{request.Method} {request.RequestUri?.AbsolutePath}");
            return Task.FromResult(Responder(request));
        }
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
