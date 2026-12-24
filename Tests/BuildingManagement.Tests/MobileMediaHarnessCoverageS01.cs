using System.Net.Http.Json;
using System.Reflection;
using System.Security.Claims;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared harness for S01 coverage of the mobile media endpoints. It hosts a minimal
/// in-memory ASP.NET Core pipeline that maps the real media endpoint delegates of
/// <c>MobileApiRegistration</c> and serves them through a TestServer, with the real DVR
/// service, MediaMTX client, mobile request authorizer and stream-token service backed by
/// EF InMemory and stub HTTP handlers. No SQL Server is involved.
/// </summary>
internal sealed partial class MobileMediaHarnessCoverageS01 : IAsyncDisposable
{
    public const string BuildingId = "coverage-s01-building";
    public const string SecurityStamp = "coverage-s01-stamp";
    public const string AdminEmail = "admin@coverage-s01.test";
    public const string DvrHost = "192.168.10.20";
    public const int DvrPort = 554;

    private readonly WebApplication _app;

    private MobileMediaHarnessCoverageS01(bool hlsConfigured)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("mobile-media-s01-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Factory = new InMemoryDbContextFactoryCoverageS01(options);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development" });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef",
            ["MediaMtx:ApiUrl"] = "http://mediamtx.coverage-s01.test:9997/",
            ["MediaMtx:HlsBaseUrl"] = hlsConfigured ? "http://mediamtx.coverage-s01.test:8888/" : null
        });
        Configuration = builder.Configuration;

        Encryption = new AesEncryptionService(Configuration);
        DvrService = new DvrService(Factory, Encryption, NullLogger<DvrService>.Instance);
        MediaHandler = new StubHttpMessageHandlerCoverageS01(_ => new HttpResponseMessage());
        MediaMtx = new MediaMtxService(
            new HttpClient(MediaHandler, disposeHandler: false), Configuration,
            NullLogger<MediaMtxService>.Instance);
        StreamTokens = new MobileStreamTokenService(Configuration);
        StreamHandler = new StubHttpMessageHandlerCoverageS01(_ => new HttpResponseMessage());
        Accessor = new PrincipalAccessorCoverageS01();
        Authorizer = new MobileRequestAuthorizer(
            Factory,
            new IdentityAccountAuthenticationService(
                Factory, new Mock<IPasswordHasher>().Object,
                NullLogger<IdentityAccountAuthenticationService>.Instance),
            new TenantFeatureEntitlementService(Factory));

        builder.Services.AddSingleton<IConfiguration>(Configuration);
        builder.Services.AddSingleton(Factory);
        builder.Services.AddSingleton(Encryption);
        builder.Services.AddSingleton(DvrService);
        builder.Services.AddSingleton(MediaMtx);
        builder.Services.AddSingleton(StreamTokens);
        builder.Services.AddSingleton(Authorizer);
        builder.Services.AddSingleton(Accessor);
        builder.Services.AddSingleton<IHttpClientFactory>(new StubHttpClientFactoryCoverageS01(StreamHandler));
        builder.Services.AddAuthentication("Test")
            .AddScheme<AuthenticationSchemeOptions, PrincipalAuthHandlerCoverageS01>("Test", null);
        builder.Services.AddAuthorization(options => options.AddPolicy(
            "MobileBearer", policy => policy.AddAuthenticationSchemes("Test").RequireAuthenticatedUser()));

        _app = builder.Build();
        _app.UseAuthentication();
        _app.UseAuthorization();
        foreach (var name in new[] { "MapMediaEndpoints4", "MapMediaEndpoints12" })
        {
            var method = typeof(MobileApiRegistration).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static)
                ?? throw new InvalidOperationException($"Mobile media mapping method {name} was not found.");
            method.Invoke(null, [_app]);
        }
        _app.StartAsync().GetAwaiter().GetResult();
        var server = (TestServer)_app.Services.GetRequiredService<Microsoft.AspNetCore.Hosting.Server.IServer>();
        Client = server.CreateClient();
    }

    public IDbContextFactory<AppDbContext> Factory { get; }
    public IConfiguration Configuration { get; }
    public AesEncryptionService Encryption { get; }
    public DvrService DvrService { get; }
    public MediaMtxService MediaMtx { get; }
    public MobileStreamTokenService StreamTokens { get; }
    public MobileRequestAuthorizer Authorizer { get; }
    public StubHttpMessageHandlerCoverageS01 MediaHandler { get; }
    public StubHttpMessageHandlerCoverageS01 StreamHandler { get; }
    public PrincipalAccessorCoverageS01 Accessor { get; }
    public HttpClient Client { get; }

    public Guid AccountId { get; } = Guid.NewGuid();
    public Guid PersonId { get; } = Guid.NewGuid();
    public Guid TenantId { get; } = Guid.NewGuid();
    public Guid PlanId { get; } = Guid.NewGuid();
    public Guid DeviceId { get; private set; }
    public Guid CameraId { get; private set; }
    public string DeviceIdText => DeviceId.ToString("N");
    public string CameraIdText => CameraId.ToString("N");

    public static async Task<MobileMediaHarnessCoverageS01> CreateAsync(bool hlsConfigured = true)
    {
        var harness = new MobileMediaHarnessCoverageS01(hlsConfigured);
        await harness.SeedAdminContextAsync();
        return harness;
    }

    public ClaimsPrincipal CreatePrincipal(bool impersonated = false, string? buildingId = BuildingId, string role = "admin")
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, AccountId.ToString("D")),
            new(ClaimTypes.Name, "Coverage Admin"),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Email, AdminEmail),
            new("securityStamp", SecurityStamp),
            new("tenant_id", TenantId.ToString("D"))
        };
        if (buildingId is not null) claims.Add(new Claim("building_id", buildingId));
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    public ClaimsPrincipal CreateAnonymousPrincipal() => new(new ClaimsIdentity(authenticationType: "Test"));

    public async Task<(int Status, string Body)> InvokeAsync(
        string method, string path, ClaimsPrincipal user, object? body = null,
        IReadOnlyDictionary<string, string>? query = null)
    {
        var result = await SendAsync(method, path, user, body, query);
        return (result.Status, result.Body);
    }

    public async Task<(int Status, string Body, string? ContentType)> InvokeWithContentTypeAsync(
        string method, string path, ClaimsPrincipal user, object? body = null,
        IReadOnlyDictionary<string, string>? query = null) =>
        await SendAsync(method, path, user, body, query);

    private async Task<(int Status, string Body, string? ContentType)> SendAsync(
        string method, string path, ClaimsPrincipal user, object? body,
        IReadOnlyDictionary<string, string>? query)
    {
        Accessor.Current = user;
        if (query is { Count: > 0 })
            path += "?" + string.Join("&", query.Select(pair =>
                Uri.EscapeDataString(pair.Key) + "=" + Uri.EscapeDataString(pair.Value)));
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body);
        using var response = await Client.SendAsync(request);
        return ((int)response.StatusCode, await response.Content.ReadAsStringAsync(),
            response.Content.Headers.ContentType?.MediaType);
    }

    public async Task<(int Status, string Body)> GetAsync(string path, ClaimsPrincipal user) =>
        await InvokeAsync("GET", path, user);

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
