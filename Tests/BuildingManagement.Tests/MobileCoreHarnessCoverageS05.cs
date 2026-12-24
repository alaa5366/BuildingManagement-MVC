using System.Net.Http.Json;
using System.Security.Claims;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Maps the mobile Services endpoints into a minimal in-memory host backed by TestServer, so the
/// real routing and parameter-binding pipeline runs without SQL Server or a real tenant database.
/// Every harness owns an isolated EF InMemory database seeded with one active tenant, building,
/// admin and resident.
/// </summary>
internal sealed partial class MobileCoreHarnessCoverageS05 : IDisposable
{
    public const string BuildingId = "bld-s05";
    public const string ApartmentId = "apt-s05-1";
    public const string SecondApartmentId = "apt-s05-2";
    public const string ClosedApartmentId = "apt-s05-closed";
    public const string SecurityStamp = "stamp-s05";
    public const string AdminEmail = "admin@s05.test";
    public const string ResidentEmail = "resident@s05.test";

    public static readonly Guid TenantId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    public static readonly Guid AdminAccountId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    public static readonly Guid ResidentAccountId = Guid.Parse("33333333-3333-3333-3333-333333333333");
    public static readonly Guid AdminPersonId = Guid.Parse("44444444-4444-4444-4444-444444444444");
    public static readonly Guid ResidentPersonId = Guid.Parse("55555555-5555-5555-5555-555555555555");

    private readonly WebApplication _app;
    private readonly HttpClient _client;
    private readonly UserHolderCoverageS05 _user;

    private MobileCoreHarnessCoverageS05(
        WebApplication app, HttpClient client, DbContextOptions<AppDbContext> options,
        Mock<IAuditLogger> audit, UserHolderCoverageS05 user)
    {
        _app = app;
        _client = client;
        Options = options;
        Audit = audit;
        _user = user;
    }

    public DbContextOptions<AppDbContext> Options { get; }

    public Mock<IAuditLogger> Audit { get; }

    public IServiceProvider Services => _app.Services;

    public static string CurrentMonthKey =>
        DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

    public static string Today =>
        DateTime.UtcNow.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static MobileCoreHarnessCoverageS05 Create()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactoryCoverageS05(options);
        using (var seed = new AppDbContext(options))
        {
            SeedBaseline(seed);
            seed.SaveChanges();
        }

        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var user = new UserHolderCoverageS05();
        var identity = new IdentityAccountAuthenticationService(factory, Mock.Of<IPasswordHasher>());
        var entitlements = new TenantFeatureEntitlementService(factory);
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(factory);
        builder.Services.AddSingleton(identity);
        builder.Services.AddSingleton(entitlements);
        builder.Services.AddSingleton(new MobileRequestAuthorizer(factory, identity, entitlements));
        builder.Services.AddSingleton(new TargetNotificationsService(factory));
        builder.Services.AddSingleton(new TargetMaintenanceService(factory));
        builder.Services.AddSingleton(new TargetFinanceReadService(factory));
        builder.Services.AddSingleton(new TargetExpenseRevenueWorkflowService(factory, TimeProvider.System));
        builder.Services.AddSingleton(new TargetAccountIdentityResolver(factory));
        builder.Services.AddSingleton(audit.Object);
        builder.Services.AddSingleton<IAuthenticationService, StubAuthenticationServiceCoverageS05>();
        builder.Services.AddAuthorization(options => options.AddPolicy(
            "MobileBearer", policy => policy.RequireAuthenticatedUser()));

        var app = builder.Build();
        app.Use(async (context, next) =>
        {
            if (user.Current is not null) context.User = user.Current;
            await next(context);
        });
        app.UseAuthorization();
        var map = typeof(MobileApiRegistration).GetMethod(
            "MapServicesEndpoints18",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException("MapServicesEndpoints18 was not found.");
        map.Invoke(null, [app]);
        app.Start();

        return new MobileCoreHarnessCoverageS05(app, app.GetTestClient(), options, audit, user);
    }

    public AppDbContext CreateDbContext() => new(Options);

    public void Mutate(Action<AppDbContext> change)
    {
        using var db = CreateDbContext();
        change(db);
        db.SaveChanges();
    }

    public async Task<MobileResponseCoverageS05> SendAsync(
        string method,
        string route,
        ClaimsPrincipal user,
        object? body = null,
        IEnumerable<KeyValuePair<string, string?>>? query = null,
        IReadOnlyDictionary<string, string?>? routeValues = null)
    {
        _user.Current = user;
        var path = route;
        if (routeValues is not null)
            foreach (var pair in routeValues)
                path = path.Replace("{" + pair.Key + "}", Uri.EscapeDataString(pair.Value ?? ""),
                    StringComparison.OrdinalIgnoreCase);
        if (query is not null)
            path += "?" + string.Join("&", query.Select(pair =>
                $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value ?? "")}"));

        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (body is not null) request.Content = JsonContent.Create(body, body.GetType());
        using var response = await _client.SendAsync(request);
        return new MobileResponseCoverageS05((int)response.StatusCode,
            await response.Content.ReadAsStringAsync());
    }

    public static ClaimsPrincipal Admin(
        string? buildingId = BuildingId,
        string? stamp = SecurityStamp,
        params Claim[] extra) =>
        Principal("admin", AdminAccountId, AdminEmail, buildingId, null, stamp, extra);

    public static ClaimsPrincipal Resident(
        string? buildingId = BuildingId,
        string? apartmentId = ApartmentId,
        string? stamp = SecurityStamp,
        params Claim[] extra) =>
        Principal("resident", ResidentAccountId, ResidentEmail, buildingId, apartmentId, stamp, extra);

    public static ClaimsPrincipal Principal(
        string role,
        Guid accountId,
        string email,
        string? buildingId,
        string? apartmentId,
        string? stamp,
        params Claim[] extra)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new(ClaimTypes.Name, role),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Email, email),
            new("tenant_id", TenantId.ToString("D"))
        };
        if (buildingId is not null) claims.Add(new Claim("building_id", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartment_id", apartmentId));
        if (stamp is not null) claims.Add(new Claim("securityStamp", stamp));
        claims.AddRange(extra);
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "Test"));
    }

    public void Dispose()
    {
        _client.Dispose();
        _app.StopAsync().GetAwaiter().GetResult();
        ((IDisposable)_app).Dispose();
    }

    /// <summary>Mutable per-request principal injected by the harness middleware.</summary>
    private sealed class UserHolderCoverageS05
    {
        public ClaimsPrincipal? Current { get; set; }
    }

    private sealed class TestDbContextFactoryCoverageS05(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private sealed class StubAuthenticationServiceCoverageS05 : IAuthenticationService
    {
        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.NoResult());

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal,
            AuthenticationProperties? properties) => Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;
    }
}

/// <summary>Status code and raw body captured from one in-process mobile endpoint invocation.</summary>
internal sealed record MobileResponseCoverageS05(int StatusCode, string Body);
