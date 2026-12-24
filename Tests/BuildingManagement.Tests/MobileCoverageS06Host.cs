using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Minimal ASP.NET Core host that maps only the S06 mobile endpoint segments
/// (settings, polls, audit, languages, backups) on top of an EF InMemory database and
/// a header-driven test authentication scheme, so the endpoint lambdas can be exercised
/// without SQL Server.
/// </summary>
public sealed class MobileCoverageS06Host : IAsyncDisposable
{
    /// <summary>E-mail used for the SuperAdmin allow-list in this host.</summary>
    public const string SuperAdminEmail = "superadmin@example.invalid";
    /// <summary>Encryption key shared by the in-memory services.</summary>
    public const string EncryptionKey = "0123456789abcdef0123456789abcdef";

    private readonly WebApplication _app;
    private readonly string _root;

    private MobileCoverageS06Host(WebApplication app, HttpClient client, DbContextOptions<AppDbContext> options,
        Mock<IAuditLogger> audit, string root)
    {
        _app = app;
        Client = client;
        DbOptions = options;
        Audit = audit;
        _root = root;
    }

    /// <summary>HTTP client talking to the in-memory host.</summary>
    public HttpClient Client { get; }
    /// <summary>Resolves services from the running host.</summary>
    public IServiceProvider Services => _app.Services;
    /// <summary>Options used to open the seeding context.</summary>
    public DbContextOptions<AppDbContext> DbOptions { get; }
    /// <summary>Audit logger mock the endpoints and services receive.</summary>
    public Mock<IAuditLogger> Audit { get; }

    /// <summary>Builds and starts the host with a fresh InMemory database.</summary>
    public static async Task<MobileCoverageS06Host> StartAsync()
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-s06-host-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ContentRootPath = root
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Encryption:SecretKey"] = EncryptionKey,
            ["Jwt:SigningKey"] = EncryptionKey
        });

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("mobile-s06-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.QueryPageAsync(It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<DateTime?>(), It.IsAny<DateTime?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string?>()))
            .ReturnsAsync(() => new BuildingManagementMvc.Models.PagedResult<AuditEntryDoc>
            {
                CurrentPage = 1, PageSize = 25, TotalItems = 0
            });

        builder.Services.AddSingleton(options);
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>, MobileCoverageS06DbContextFactory>();
        builder.Services.AddSingleton<IAuditLogger>(audit.Object);
        builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
        builder.Services.AddSingleton<IEncryptionService>(services =>
            new AesEncryptionService(services.GetRequiredService<IConfiguration>()));
        builder.Services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        builder.Services.AddMemoryCache();
        builder.Services.AddAntiforgery();
        builder.Services.AddAuthentication("MobileBearer")
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, MobileCoverageS06AuthHandler>("MobileBearer", null);
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("MobileBearer", policy => policy
                .AddAuthenticationSchemes("MobileBearer")
                .RequireAuthenticatedUser());
        builder.Services.AddRateLimiter(limiter =>
            limiter.AddPolicy("mobile-login", _ => RateLimitPartition.GetNoLimiter("s06")));

        builder.Services.AddScoped<IdentityAccountAuthenticationService>();
        builder.Services.AddScoped<TenantFeatureEntitlementService>();
        builder.Services.AddScoped<MobileRequestAuthorizer>();
        builder.Services.AddScoped<LanguageAdministrationService>();
        builder.Services.AddScoped<SettingsService>();
        builder.Services.AddScoped<TwoFactorService>();
        builder.Services.AddScoped<TargetPollsService>();
        builder.Services.AddScoped<BackupService>();
        builder.Services.AddScoped<ScheduledBackupService>();
        builder.Services.AddScoped<MobileSessionStore>();
        builder.Services.AddSingleton<BuildingsService>();
        builder.Services.AddSingleton<BuildingSqlStore>();

        var app = builder.Build();
        SuperAdminIdentityPolicy.Configure(SuperAdminEmail);
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            var feature = context.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerFeature>();
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsync(feature?.Error.ToString() ?? "unhandled-error");
        }));
        app.UseAuthentication();
        app.UseAuthorization();
        app.UseAntiforgery();
        app.UseRateLimiter();

        var environment = app.Services.GetRequiredService<IWebHostEnvironment>();
        Map(app, "MapSettingsEndpoints6");
        Map(app, "MapPollsEndpoints21");
        Map(app, "MapAuditEndpoints11");
        Map(app, "MapLanguagesEndpoints24", environment);
        Map(app, "MapBackupsEndpoints27");

        await app.StartAsync();
        return new MobileCoverageS06Host(app, app.GetTestClient(), options, audit, root);
    }

    private static void Map(WebApplication app, string methodName, params object[] extraArguments)
    {
        var method = typeof(MobileApiRegistration).GetMethod(methodName,
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
            ?? throw new InvalidOperationException("Mapping method not found: " + methodName);
        var arguments = new object[] { app }.Concat(extraArguments).ToArray();
        try
        {
            method.Invoke(null, arguments);
        }
        catch (System.Reflection.TargetInvocationException exception) when (exception.InnerException is not null)
        {
            throw exception.InnerException;
        }
    }

    /// <summary>Opens a context over the shared InMemory database for seeding or assertions.</summary>
    public AppDbContext CreateDbContext() => new(DbOptions);

    /// <summary>Creates a client that authenticates as the supplied account context.</summary>
    public HttpClient CreateClient(string accountId, string role, string? buildingId = null,
        string? apartmentId = null, Guid? tenantId = null, string? stamp = "s06-stamp",
        string? email = null, bool impersonated = false, bool freshMfa = false, string[]? permissions = null,
        bool omitAccountId = false)
    {
        var client = _app.GetTestClient();
        client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.AccountHeader, accountId);
        if (omitAccountId)
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.OmitAccountIdHeader, "true");
        client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.RoleHeader, role);
        if (!string.IsNullOrWhiteSpace(buildingId))
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.BuildingHeader, buildingId);
        if (!string.IsNullOrWhiteSpace(apartmentId))
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.ApartmentHeader, apartmentId);
        if (tenantId.HasValue)
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.TenantHeader, tenantId.Value.ToString("D"));
        if (!string.IsNullOrWhiteSpace(stamp))
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.StampHeader, stamp);
        if (!string.IsNullOrWhiteSpace(email))
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.EmailHeader, email);
        if (impersonated)
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.ImpersonatedHeader, "true");
        if (freshMfa)
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.FreshMfaHeader, "true");
        if (permissions is { Length: > 0 })
            client.DefaultRequestHeaders.Add(MobileCoverageS06AuthHandler.PermissionsHeader, string.Join(',', permissions));
        return client;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.StopAsync();
        await _app.DisposeAsync();
        try { Directory.Delete(_root, recursive: true); } catch { /* best-effort cleanup */ }
    }
}
