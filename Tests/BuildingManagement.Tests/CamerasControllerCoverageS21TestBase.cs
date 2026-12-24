using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared fixture for the S21 camera coverage tests: an isolated in-memory database,
/// a configurable HLS base URL/environment, a fake upstream HTTP endpoint, and a
/// controllable URL helper.
/// </summary>
public abstract class CamerasControllerCoverageS21TestBase
{
    /// <summary>The building used by the seeded camera devices.</summary>
    protected const string BuildingId = "building-1";

    /// <summary>The HLS origin used for proxying in most tests.</summary>
    protected const string HlsBaseUrl = "http://hls.test";

    private readonly DbContextOptions<AppDbContext> _options;

    protected CamerasControllerCoverageS21TestBase()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    /// <summary>Creates a controller with the requested caller, HLS configuration and upstream behavior.</summary>
    protected CamerasController CreateController(
        string role,
        string? buildingId = BuildingId,
        string? hlsBaseUrl = HlsBaseUrl,
        bool development = true,
        Func<HttpRequestMessage, HttpResponseMessage>? responder = null,
        Func<UrlActionContext, string?>? urlAction = null)
    {
        var factory = new TestDbContextFactory(_options);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["MediaMtx:HlsBaseUrl"] = hlsBaseUrl
            })
            .Build();
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.EnvironmentName).Returns(development ? "Development" : "Production");
        env.SetupGet(item => item.WebRootPath).Returns(AppContext.BaseDirectory);
        var controller = new CamerasController(
            new BuildingsService(
                new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
                NullLogger<BuildingsService>.Instance),
            new DvrService(
                factory,
                new AesEncryptionService(new ConfigurationBuilder()
                    .AddInMemoryCollection(new Dictionary<string, string?>
                    {
                        ["Encryption:SecretKey"] = "cameras-coverage-s21-key"
                    })
                    .Build()),
                NullLogger<DvrService>.Instance),
            configuration,
            NullLogger<CamerasController>.Instance,
            env.Object,
            new FakeHttpClientFactory(
                responder ?? (_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK))));

        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.Url = new FakeUrlHelper(urlAction);
        return controller;
    }

    /// <summary>Seeds a building row.</summary>
    protected async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Seeds a DVR device (and its building when missing) with the given channels and
    /// returns the first channel identifier.
    /// </summary>
    protected async Task<string> SeedDeviceAsync(
        bool deviceActive = true,
        params (int Number, string Name, bool Active)[] channels)
    {
        var deviceId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        if (!await db.Buildings.AnyAsync(item => item.Id == BuildingId))
            db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId,
            BuildingId = BuildingId,
            Name = "DVR",
            HostAddress = "192.168.1.50",
            Port = 554,
            IsActive = deviceActive,
            CreatedAtUtc = DateTime.UtcNow
        });
        foreach (var (number, name, active) in channels)
        {
            db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
            {
                ChannelId = Guid.NewGuid(),
                MediaDeviceId = deviceId,
                BuildingId = BuildingId,
                Name = name,
                ChannelNumber = number,
                IsActive = active,
                CreatedAtUtc = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        return (await db.MediaDeviceChannels.FirstAsync()).ChannelId.ToString("N");
    }

    /// <summary>HTTP client factory backed by a single fake handler.</summary>
    protected sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(new FakeHandler(responder), disposeHandler: true);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    /// <summary>URL helper that either delegates to a callback or builds deterministic proxy URLs.</summary>
    protected sealed class FakeUrlHelper(Func<UrlActionContext, string?>? action = null) : IUrlHelper
    {
        public ActionContext ActionContext => new();

        public string? Action(UrlActionContext actionContext)
        {
            if (action is not null) return action(actionContext);
            var values = new RouteValueDictionary(actionContext.Values);
            return $"/{actionContext.Controller}/{actionContext.Action}" +
                   $"?cameraId={values["cameraId"]}&resource={values["resource"]}";
        }

        public string? Content(string? contentPath) => contentPath;

        public bool IsLocalUrl(string? url) => url?.StartsWith('/') == true;

        public string? Link(string? url, object? routeValues) => url;

        public string? RouteUrl(UrlRouteContext routeContext) => null;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
