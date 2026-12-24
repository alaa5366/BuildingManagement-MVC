using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared InMemory-backed AccountController factory for the S19 login and PIN coverage tests.
/// Every fixture instance owns a private database, so tests never touch SQL Server or each other.
/// </summary>
internal sealed partial class AccountControllerFixtureCoverageS19 : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;

    public AccountControllerFixtureCoverageS19()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s19-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Cache = new MemoryCache(new MemoryCacheOptions());
        Configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
    }

    public IMemoryCache Cache { get; }

    public IConfiguration Configuration { get; }

    public AppDbContext CreateDbContext() => new(_options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());

    public BuildingsService CreateBuildings() =>
        new(new BuildingSqlStore(this, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);

    public IdentityAccountAuthenticationService CreateIdentityAuth() =>
        new(this, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance);

    public QrSecurityService CreateQrSecurity() =>
        new(this, Configuration, NullLogger<QrSecurityService>.Instance);

    public AccountController CreateController(
        LoginThrottle? throttle = null,
        CapturingAuthenticationServiceCoverageS19? authentication = null)
    {
        var buildings = CreateBuildings();
        var controller = new AccountController(
            identityAuth: CreateIdentityAuth(),
            buildings: buildings,
            throttle: throttle ?? new LoginThrottle(Cache),
            twoFactor: new TwoFactorService(this, new AesEncryptionService(Configuration),
                NullLogger<TwoFactorService>.Instance),
            qrGenerator: new QrGeneratorService(),
            targetQr: new TargetQrService(this),
            settings: new SettingsService(this, new NoOpAuditLoggerCoverageS19(), buildings,
                new AesEncryptionService(Configuration), new BcryptPasswordHasher(),
                NullLogger<SettingsService>.Instance),
            roleContexts: new RoleContextSelectionService(buildings),
            logger: NullLogger<AccountController>.Instance);

        var http = new DefaultHttpContext();
        var services = new ServiceCollection();
        services.AddControllersWithViews();
        services.AddSingleton<IAuthenticationService>(
            authentication ?? new CapturingAuthenticationServiceCoverageS19());
        http.RequestServices = services.BuildServiceProvider();
        http.Features.Set<ISessionFeature>(new SessionFeatureCoverageS19
        {
            Session = new TestSessionCoverageS19()
        });
        controller.ControllerContext = new ControllerContext(
            new ActionContext(http, new RouteData(), new ControllerActionDescriptor()));
        controller.TempData = new TempDataDictionary(http, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    /// <summary>Registers enough failures to lock the account key derived from the identifier.</summary>
    public static void LockAccountCoverageS19(LoginThrottle throttle, string identifier)
    {
        var key = identifier.Contains('@')
            ? "acct:" + identifier.Trim().ToLowerInvariant()
            : "acct:" + AuthHelpers.NormalizePhone(identifier);
        for (var index = 0; index < 5; index++) throttle.RegisterFailure(key, null);
    }
}

/// <summary>Captures the principal and properties passed to SignInAsync so tests can assert the issued session.</summary>
internal sealed class CapturingAuthenticationServiceCoverageS19 : IAuthenticationService
{
    public ClaimsPrincipal? SignedInPrincipal { get; private set; }

    public AuthenticationProperties? SignedInProperties { get; private set; }

    public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
        Task.FromResult(AuthenticateResult.NoResult());

    public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;

    public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;

    public Task SignInAsync(
        HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
    {
        SignedInPrincipal = principal;
        SignedInProperties = properties;
        return Task.CompletedTask;
    }

    public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
        Task.CompletedTask;
}

/// <summary>Minimal in-memory session used instead of the ASP.NET Core distributed session.</summary>
internal sealed class TestSessionCoverageS19 : ISession
{
    private readonly Dictionary<string, byte[]> _values = new(StringComparer.Ordinal);

    public bool IsAvailable => true;

    public string Id { get; } = Guid.NewGuid().ToString("N");

    public IEnumerable<string> Keys => _values.Keys;

    public void Clear() => _values.Clear();

    public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    public void Remove(string key) => _values.Remove(key);

    public void Set(string key, byte[] value) => _values[key] = value;

    public bool TryGetValue(string key, out byte[] value) => _values.TryGetValue(key, out value!);
}

/// <summary>Exposes a session through the request feature collection.</summary>
internal sealed class SessionFeatureCoverageS19 : ISessionFeature
{
    public ISession Session { get; set; } = null!;
}

/// <summary>Audit logger that discards every entry; used where auditing is irrelevant to the test.</summary>
internal sealed class NoOpAuditLoggerCoverageS19 : IAuditLogger
{
    public Task LogAsync(
        string action, string? buildingId = null, string? apartmentId = null,
        string? userId = null, string? userRole = null, object? metadata = null, string severity = "info") =>
        Task.CompletedTask;

    public Task<List<AuditEntryDoc>> QueryAsync(
        string? buildingId = null, string? apartmentId = null, string? userId = null,
        DateTime? from = null, DateTime? to = null, string? action = null, string? severity = null,
        int limit = 100, string? correlationId = null) =>
        Task.FromResult(new List<AuditEntryDoc>());

    public Task<BuildingManagementMvc.Models.PagedResult<AuditEntryDoc>> QueryPageAsync(
        string? buildingId, string? apartmentId, string? userId, DateTime? from, DateTime? to,
        string? action, string? severity, int page, int pageSize, string? correlationId = null) =>
        Task.FromResult(new BuildingManagementMvc.Models.PagedResult<AuditEntryDoc>());
}
