using System.Security.Claims;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Minimal in-memory host for the S02 mobile finance endpoint groups. It maps the real
/// endpoint registration methods onto a TestServer pipeline with EF InMemory services,
/// so the endpoint bodies run without SQL Server.
/// </summary>
internal sealed class MobileFinanceTestHostCoverageS02 : IAsyncDisposable
{
    public const string BuildingId = "b1";
    public const string ApartmentId = "a1";
    public const string AdminEmail = "admin@example.test";

    private readonly WebApplication _app;
    private readonly MobileFinanceSeedCoverageS02 _seed;

    private MobileFinanceTestHostCoverageS02(
        WebApplication app, MobileFinanceSeedCoverageS02 seed, DbContextOptions<AppDbContext> options,
        InMemoryDbContextFactoryCoverageS02 factory, FakeBuildingSqlStoreCoverageS02 buildingStore,
        RecordingAuditLoggerCoverageS02 audit)
    {
        _app = app;
        _seed = seed;
        Options = options;
        Factory = factory;
        BuildingStore = buildingStore;
        Audit = audit;
        Client = app.GetTestClient();
    }

    public Guid TenantId => _seed.TenantId;
    public Guid AccountId => _seed.AccountId;
    public Guid PeriodId => _seed.PeriodId;
    public Guid PlanId => _seed.PlanId;
    public Guid SubscriptionId => _seed.SubscriptionId;
    public string SecurityStamp => _seed.SecurityStamp;
    public string MonthKey => _seed.MonthKey;
    public DbContextOptions<AppDbContext> Options { get; }
    public InMemoryDbContextFactoryCoverageS02 Factory { get; }
    public FakeBuildingSqlStoreCoverageS02 BuildingStore { get; }
    public RecordingAuditLoggerCoverageS02 Audit { get; }
    public HttpClient Client { get; }
    public string ContentRoot => _app.Environment.ContentRootPath;

    public AppDbContext CreateDbContext() => Factory.CreateDbContext();

    public static async Task<MobileFinanceTestHostCoverageS02> CreateAsync(
        string role,
        string[] mapMethods,
        bool seedBaseData = true,
        Action<AppDbContext>? seed = null,
        Action<TestIdentityCoverageS02>? customizeClaims = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("S02-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new InMemoryDbContextFactoryCoverageS02(options);
        var seedHost = new MobileFinanceSeedCoverageS02(DateTime.UtcNow.ToString("yyyy-MM"));

        if (seedBaseData)
        {
            await using var db = factory.CreateDbContext();
            seedHost.SeedBase(db);
            await db.SaveChangesAsync();
        }
        if (seed is not null)
        {
            await using var db = factory.CreateDbContext();
            seed(db);
            await db.SaveChangesAsync();
        }

        var contentRoot = Path.Combine(Path.GetTempPath(), "bm-s02-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(contentRoot, "wwwroot"));
        SuperAdminIdentityPolicy.Configure(AdminEmail);

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ContentRootPath = contentRoot,
            WebRootPath = Path.Combine(contentRoot, "wwwroot"),
            EnvironmentName = "Development"
        });
        builder.WebHost.UseTestServer();
        builder.Logging.ClearProviders();

        var identity = new TestIdentityCoverageS02();
        identity.Claims.AddRange(ClaimsFor(role, seedHost));
        customizeClaims?.Invoke(identity);
        var audit = new RecordingAuditLoggerCoverageS02();
        var buildingStore = new FakeBuildingSqlStoreCoverageS02(factory)
        {
            Current = new Building
            {
                Id = BuildingId,
                Name = "S02 Building",
                BuildingNumber = "S02-1",
                ExpenseCategories = [new FinancialCategory { Id = "exp-1", Name = "Utilities", Color = "#112233", Order = 0 }],
                RevenueCategories = [new FinancialCategory { Id = "rev-1", Name = "Rent", Color = "#445566", Order = 0 }]
            }
        };

        builder.Services.AddSingleton(factory);
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(factory);
        builder.Services.AddSingleton(identity);
        builder.Services.AddSingleton(audit);
        builder.Services.AddSingleton<IAuditLogger>(audit);
        builder.Services.AddSingleton(buildingStore);
        builder.Services.AddScoped(serviceProvider => new BuildingsService(
            serviceProvider.GetRequiredService<FakeBuildingSqlStoreCoverageS02>(),
            NullLogger<BuildingsService>.Instance));
        builder.Services.AddScoped(serviceProvider => new CategoriesService(
            serviceProvider.GetRequiredService<BuildingsService>(),
            serviceProvider.GetRequiredService<IAuditLogger>()));
        builder.Services.AddScoped(_ => new TargetWalletReadService(factory));
        builder.Services.AddScoped(_ => new TargetFinanceReadService(factory));
        builder.Services.AddScoped(serviceProvider => new ReportsService(
            serviceProvider.GetRequiredService<TargetWalletReadService>(),
            serviceProvider.GetRequiredService<TargetFinanceReadService>()));
        builder.Services.AddScoped(_ => new TargetExpenseRevenueWorkflowService(factory, TimeProvider.System));
        builder.Services.AddScoped(_ => new TargetDepositWorkflowService(factory, TimeProvider.System));
        builder.Services.AddScoped(_ => new TargetAccountIdentityResolver(factory));
        builder.Services.AddScoped(_ => new TenantFeatureEntitlementService(factory));
        builder.Services.AddScoped(_ => new IdentityAccountAuthenticationService(factory, new BcryptPasswordHasher()));
        builder.Services.AddScoped(serviceProvider => new MobileRequestAuthorizer(
            factory,
            serviceProvider.GetRequiredService<IdentityAccountAuthenticationService>(),
            serviceProvider.GetRequiredService<TenantFeatureEntitlementService>()));
        builder.Services.AddScoped(serviceProvider => new TenantBillingService(
            factory,
            serviceProvider.GetRequiredService<IWebHostEnvironment>(),
            NullLogger<TenantBillingService>.Instance));

        builder.Services.AddAuthentication("MobileBearer")
            .AddScheme<AuthenticationSchemeOptions, TestMobileBearerHandlerCoverageS02>("MobileBearer", null);
        builder.Services.AddAuthorization(options => options.AddPolicy("MobileBearer", policy =>
            policy.AddAuthenticationSchemes("MobileBearer").RequireAuthenticatedUser()));

        var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        foreach (var methodName in mapMethods)
        {
            var method = typeof(MobileApiRegistration).GetMethod(
                methodName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?? throw new InvalidOperationException($"Mapping method {methodName} was not found.");
            method.Invoke(null, [app]);
        }
        await app.StartAsync();

        return new MobileFinanceTestHostCoverageS02(app, seedHost, options, factory, buildingStore, audit);
    }

    private static IEnumerable<Claim> ClaimsFor(string role, MobileFinanceSeedCoverageS02 host)
    {
        yield return new Claim(ClaimTypes.NameIdentifier, host.AccountId.ToString("D"));
        yield return new Claim(ClaimTypes.Name, "S02 Test Account");
        yield return new Claim(ClaimTypes.Role, role);
        yield return new Claim(ClaimTypes.Email, AdminEmail);
        yield return new Claim("securityStamp", host.SecurityStamp);
        if (role is "admin" or "resident")
        {
            yield return new Claim("building_id", BuildingId);
            yield return new Claim("apartment_id", ApartmentId);
        }
        if (role is "admin" or "resident" or "tenantbilling")
            yield return new Claim("tenant_id", host.TenantId.ToString("D"));
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        var contentRoot = ContentRoot;
        await _app.DisposeAsync();
        try { Directory.Delete(contentRoot, recursive: true); } catch (IOException) { }
    }
}
