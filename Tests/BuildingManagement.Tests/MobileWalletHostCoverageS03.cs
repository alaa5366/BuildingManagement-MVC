using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Primitives;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Minimal test host for the S03 wallet endpoint segment: builds a WebApplication, maps the
/// wallet registration methods through reflection, and invokes each route delegate directly
/// against a controlled <see cref="DefaultHttpContext"/> (authorization middleware is not run).
/// </summary>
internal sealed class MobileWalletHostCoverageS03 : IAsyncDisposable
{
    private readonly WebApplication _app;
    private readonly Dictionary<string, RequestDelegate> _handlers;

    private MobileWalletHostCoverageS03(
        WebApplication app, Dictionary<string, RequestDelegate> handlers,
        Mock<IAuditLogger> audit, MobileWalletDatabaseCoverageS03 database)
    {
        _app = app;
        _handlers = handlers;
        Audit = audit;
        Database = database;
    }

    public Mock<IAuditLogger> Audit { get; }

    public MobileWalletDatabaseCoverageS03 Database { get; }

    public static Task<MobileWalletHostCoverageS03> CreateAsync(
        MobileWalletDatabaseCoverageS03 database, bool development = true,
        string webBaseUrl = "https://example.test")
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef",
            ["MobileApi:WebBaseUrl"] = webBaseUrl
        }).Build();
        return CreateAsync(database, configuration, development);
    }

    public static Task<MobileWalletHostCoverageS03> CreateAsync(
        MobileWalletDatabaseCoverageS03 database, IConfiguration configuration, bool development = true)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Environment.EnvironmentName = development ? "Development" : "Production";
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("MobileBearer")
            .AddScheme<AuthenticationSchemeOptions, NoopMobileAuthenticationHandlerCoverageS03>("MobileBearer", null);
        builder.Services.AddAuthorization();
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(database);
        var wallet = new TargetWalletReadService(database);
        var cloudinary = new CloudinaryService(configuration, NullLogger<CloudinaryService>.Instance);
        builder.Services.AddSingleton(new MobileRequestAuthorizer(database,
            new IdentityAccountAuthenticationService(database, Mock.Of<IPasswordHasher>()),
            new TenantFeatureEntitlementService(database)));
        builder.Services.AddSingleton(wallet);
        builder.Services.AddSingleton(new TargetDepositWorkflowService(database, TimeProvider.System));
        builder.Services.AddSingleton(new TargetAccountIdentityResolver(database));
        builder.Services.AddSingleton(new InvoiceService(database, wallet));
        builder.Services.AddSingleton(new InvoicePdfService());
        builder.Services.AddSingleton(new QrSecurityService(database, configuration, NullLogger<QrSecurityService>.Instance));
        builder.Services.AddSingleton(cloudinary);
        builder.Services.AddSingleton(new WalletReceiptAccessService(database, cloudinary));
        var audit = new Mock<IAuditLogger>();
        builder.Services.AddSingleton(audit.Object);

        var app = builder.Build();
        var flags = BindingFlags.NonPublic | BindingFlags.Static;
        typeof(MobileApiRegistration).GetMethod("MapWalletEndpoints19", flags)!.Invoke(null, [app]);
        typeof(MobileApiRegistration).GetMethod("MapWalletEndpoints20", flags)!.Invoke(null, [app, configuration, app.Environment]);

        var handlers = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is not null)
            .ToDictionary(
                endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods[0] + " " + endpoint.RoutePattern.RawText,
                endpoint => endpoint.RequestDelegate!);
        return Task.FromResult(new MobileWalletHostCoverageS03(app, handlers, audit, database));
    }

    public async Task<HttpContext> InvokeAsync(
        string routeKey, ClaimsPrincipal user, Action<HttpContext>? configure = null)
    {
        // Each directly-invoked endpoint gets the same scoped service lifetime as a real request.
        await using var requestScope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext
        {
            RequestServices = requestScope.ServiceProvider,
            User = user
        };
        context.Request.Method = routeKey[..routeKey.IndexOf(' ')];
        context.Response.Body = new MemoryStream();
        configure?.Invoke(context);
        await _handlers[routeKey](context);
        return context;
    }

    public static void Query(HttpContext context, string query) =>
        context.Request.QueryString = new QueryString("?" + query);

    public static void RouteValues(HttpContext context, params (string Key, string Value)[] values)
    {
        foreach (var (key, value) in values) context.Request.RouteValues[key] = value;
    }

    public static void JsonBody(HttpContext context, string json)
    {
        context.Features.Set<IHttpRequestBodyDetectionFeature>(new BodyDetectionFeatureCoverageS03());
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(json));
    }

    public static void FormBody(HttpContext context, IFormFile? file)
    {
        context.Request.ContentType = "multipart/form-data; boundary=s03";
        context.Request.Form = new FormCollection(
            new Dictionary<string, StringValues>(),
            file is null ? new FormFileCollection() : new FormFileCollection { file });
    }

    public static FormFile File(byte[] content, string name = "receipt.png") =>
        new(new MemoryStream(content), 0, content.Length, "receipt", name);

    public static string ReadBody(HttpContext context)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8, leaveOpen: true);
        return reader.ReadToEnd();
    }

    public ValueTask DisposeAsync() => _app.DisposeAsync();
}

/// <summary>No-op bearer handler: authentication is supplied by the test principal; forbid/challenge map to 403/401.</summary>
internal sealed class NoopMobileAuthenticationHandlerCoverageS03 : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public NoopMobileAuthenticationHandlerCoverageS03(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(AuthenticateResult.NoResult());

    protected override Task HandleForbiddenAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        return Task.CompletedTask;
    }

    protected override Task HandleChallengeAsync(AuthenticationProperties properties)
    {
        Response.StatusCode = StatusCodes.Status401Unauthorized;
        return Task.CompletedTask;
    }
}

/// <summary>Reports that the directly-invoked request can carry a body (normally supplied by the server).</summary>
internal sealed class BodyDetectionFeatureCoverageS03 : IHttpRequestBodyDetectionFeature
{
    public bool CanHaveBody => true;
}
