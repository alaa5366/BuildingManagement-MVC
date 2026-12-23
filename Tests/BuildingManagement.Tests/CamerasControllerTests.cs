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

public sealed class CamerasControllerTests
{
    private const string BuildingId = "building-1";
    private const string HlsBaseUrl = "http://hls.test";
    private readonly DbContextOptions<AppDbContext> _options;

    public CamerasControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task Live_AsSuperAdminWithoutBuilding_RedirectsToTheDvrIndex()
    {
        var result = await CreateController("superadmin").Live(null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Dvrs", redirect.ControllerName);
    }

    [Fact]
    public async Task Live_WithoutBuilding_ReturnsNotFound()
    {
        var result = await CreateController("admin").Live(null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Live_ForAnotherBuilding_IsForbidden()
    {
        var result = await CreateController("admin", BuildingId).Live("other-building");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Live_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Live(BuildingId);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Live_ReturnsTheActiveCamerasOfTheBuilding()
    {
        await SeedBuildingAsync();
        await SeedDeviceAsync(channels: new[] { (1, "Lobby", true), (2, "Hidden", false) });

        var result = await CreateController("admin", BuildingId).Live(BuildingId);

        var view = Assert.IsType<ViewResult>(result);
        var cameras = Assert.IsType<List<CameraEntity>>(view.Model);
        var camera = Assert.Single(cameras);
        Assert.Equal("Lobby", camera.Name);
    }

    [Fact]
    public async Task GetHlsUrl_ForAnUnknownCamera_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).GetHlsUrl("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_ForAnotherBuilding_IsForbidden()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", "other-building").GetHlsUrl(cameraId);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task GetHlsUrl_WithoutHlsConfiguration_Returns503()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", BuildingId, hlsBaseUrl: null, development: false)
            .GetHlsUrl(cameraId);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status.StatusCode);
    }

    [Fact]
    public async Task GetHlsUrl_ReturnsTheApplicationStreamUrl()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", BuildingId).GetHlsUrl(cameraId);

        var json = Assert.IsType<JsonResult>(result);
        var hlsUrl = (string?)json.Value!.GetType().GetProperty("hlsUrl")!.GetValue(json.Value);
        Assert.Contains("/Cameras/Stream", hlsUrl);
        Assert.DoesNotContain(HlsBaseUrl, hlsUrl);
    }

    [Theory]
    [InlineData("../secret")]
    [InlineData("..%2fsecret")]
    [InlineData("http://evil.test/index.m3u8")]
    public async Task Stream_WithAnInvalidResource_ReturnsBadRequest(string resource)
    {
        var result = await CreateController("admin", BuildingId).Stream("camera", resource, default);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Stream_ForAnUnknownCamera_ReturnsNotFound()
    {
        var result = await CreateController("admin", BuildingId).Stream("missing", "index.m3u8", default);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Stream_WhenTheUpstreamFails_ReturnsBadGateway()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_RewritesPlaylistsToProxyUrls()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        const string playlist = "#EXTM3U\n#EXT-X-KEY:METHOD=AES-128,URI=\"key.bin\"\n#EXTINF:2.0,\nsegment1.ts\n";
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(playlist)
            });

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var content = Assert.IsType<ContentResult>(result);
        Assert.StartsWith("application/vnd.apple.mpegurl", content.ContentType);
        Assert.Contains("/Cameras/Stream", content.Content);
        Assert.DoesNotContain(HlsBaseUrl, content.Content);
        Assert.Equal("private, no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task Stream_RewritesSegmentsToABinaryFile()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", BuildingId,
            responder: _ =>
            {
                var response = new HttpResponseMessage(System.Net.HttpStatusCode.OK)
                {
                    Content = new ByteArrayContent(new byte[] { 1, 2, 3 })
                };
                response.Content.Headers.ContentType = new("video/mp2t");
                return response;
            });

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("video/mp2t", file.ContentType);
        Assert.Equal(new byte[] { 1, 2, 3 }, file.FileContents);
    }

    [Fact]
    public async Task Stream_WithAnEmptySegment_ReturnsBadGateway()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Array.Empty<byte>())
            });

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_ForAnotherBuilding_IsForbidden()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", "other-building")
            .Stream(cameraId, "index.m3u8", default);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Stream_WithoutHlsConfiguration_Returns503()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", BuildingId, hlsBaseUrl: null, development: false)
            .Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status.StatusCode);
    }

    [Fact]
    public async Task Stream_WhenAPlaylistReferencesAnotherHost_ReturnsBadGateway()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        const string playlist = "#EXTM3U\nhttp://evil.test/segment1.ts\n";
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(playlist)
            });

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_WhenAPlaylistKeyUriPointsOutsideTheStreamDirectory_ReturnsBadGateway()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        const string playlist = "#EXTM3U\n#EXT-X-KEY:METHOD=AES-128,URI=\"http://evil.test/key.bin\"\n";
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(playlist)
            });

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_WhenThePlaylistIsTooLarge_ReturnsBadGateway()
    {
        await SeedBuildingAsync();
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var playlist = "#EXTM3U\n" + new string('a', 512 * 1024);
        var controller = CreateController("admin", BuildingId,
            responder: _ => new HttpResponseMessage(System.Net.HttpStatusCode.OK)
            {
                Content = new StringContent(playlist)
            });

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    private CamerasController CreateController(
        string role,
        string? buildingId = null,
        string? hlsBaseUrl = HlsBaseUrl,
        bool development = true,
        Func<HttpRequestMessage, HttpResponseMessage>? responder = null)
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
        env.SetupGet(item => item.WebRootPath).Returns(Path.GetTempPath());
        var controller = new CamerasController(
            new BuildingsService(new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
                NullLogger<BuildingsService>.Instance),
            new DvrService(factory, new AesEncryptionService(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["Encryption:SecretKey"] = "cameras-tests-secret-key"
                }).Build()), NullLogger<DvrService>.Instance),
            configuration,
            NullLogger<CamerasController>.Instance,
            env.Object,
            new FakeHttpClientFactory(responder ?? (_ => new HttpResponseMessage(System.Net.HttpStatusCode.OK))));

        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.Url = new FakeUrlHelper();
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        await db.SaveChangesAsync();
    }

    private async Task<string> SeedDeviceAsync((int Number, string Name, bool Active)[] channels)
    {
        var deviceId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.MediaDevices.Add(new MediaDeviceEntity
        {
            MediaDeviceId = deviceId, BuildingId = BuildingId, Name = "DVR",
            HostAddress = "192.168.1.50", Port = 554, IsActive = true, CreatedAtUtc = DateTime.UtcNow
        });
        foreach (var (number, name, active) in channels)
        {
            db.MediaDeviceChannels.Add(new MediaDeviceChannelEntity
            {
                ChannelId = Guid.NewGuid(), MediaDeviceId = deviceId, BuildingId = BuildingId,
                Name = name, ChannelNumber = number, IsActive = active, CreatedAtUtc = DateTime.UtcNow
            });
        }
        await db.SaveChangesAsync();
        return (await db.MediaDeviceChannels.FirstAsync()).ChannelId.ToString("N");
    }

    private sealed class FakeHttpClientFactory(Func<HttpRequestMessage, HttpResponseMessage> responder)
        : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) =>
            new(new FakeHandler(responder), disposeHandler: true);
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class FakeUrlHelper : IUrlHelper
    {
        public ActionContext ActionContext => new();

        public string? Action(UrlActionContext actionContext)
        {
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
