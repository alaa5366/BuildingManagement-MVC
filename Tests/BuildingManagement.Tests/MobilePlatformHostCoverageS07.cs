using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Serializes the S07 mobile-platform coverage tests so the process-wide
/// SuperAdmin e-mail allow-list cannot race between test classes.
/// </summary>
[CollectionDefinition(Name)]
public sealed class MobilePlatformCollectionCoverageS07
{
    /// <summary>Name of the xUnit collection shared by the S07 tests.</summary>
    public const string Name = "MobilePlatformCoverageS07";
}

/// <summary>
/// Boots the real mobile API endpoint graph in memory (TestServer, EF InMemory, fakes)
/// so the S07 mobile-platform lambdas run without any SQL Server dependency.
/// </summary>
public sealed class MobilePlatformHostCoverageS07 : IAsyncDisposable
{
    /// <summary>E-mail configured on the SuperAdmin allow-list for this host.</summary>
    // Shared with the other mobile coverage hosts: SuperAdminIdentityPolicy is
    // process-wide, so every parallel collection must configure the same value.
    public const string SuperAdminEmail = "superadmin@example.invalid";
    /// <summary>Security stamp shared by the seeded SuperAdmin account and token claims.</summary>
    public const string SuperAdminStamp = "s07-security-stamp";

    private readonly WebApplication _app;

    private MobilePlatformHostCoverageS07(WebApplication app, TestDbContextFactoryCoverageS07 dbFactory,
        FakeBuildingStoreCoverageS07 buildingStore, Mock<IAuditLogger> audit)
    {
        _app = app;
        DbFactory = dbFactory;
        BuildingStore = buildingStore;
        Audit = audit;
        Client = app.GetTestClient();
    }

    /// <summary>HTTP client connected to the in-memory server.</summary>
    public HttpClient Client { get; }
    /// <summary>InMemory application database factory.</summary>
    public TestDbContextFactoryCoverageS07 DbFactory { get; }
    /// <summary>Fake building store driving the real <see cref="BuildingsService"/>.</summary>
    public FakeBuildingStoreCoverageS07 BuildingStore { get; }
    /// <summary>Audit-log mock verifying endpoint audit calls.</summary>
    public Mock<IAuditLogger> Audit { get; }
    /// <summary>Seeded platform SuperAdmin account id.</summary>
    public Guid SuperAdminAccountId { get; private set; }

    /// <summary>Creates and starts a host with a seeded platform SuperAdmin identity.</summary>
    public static async Task<MobilePlatformHostCoverageS07> CreateAsync()
    {
        var dbFactory = new TestDbContextFactoryCoverageS07();
        var buildingStore = new FakeBuildingStoreCoverageS07(dbFactory);
        var audit = new Mock<IAuditLogger>();

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Development",
            ContentRootPath = AppContext.BaseDirectory
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(dbFactory);
        builder.Services.AddSingleton(audit.Object);
        builder.Services.AddSingleton(new BuildingsService(buildingStore, NullLogger<BuildingsService>.Instance));
        builder.Services.AddSingleton(new TenantFeatureEntitlementService(dbFactory));
        builder.Services.AddSingleton(new TenantSubscriptionAdministrationService(dbFactory));
        builder.Services.AddSingleton(new TenantPlatformStatusService(dbFactory, NullLogger<TenantPlatformStatusService>.Instance));
        builder.Services.AddSingleton(new TenantProvisioningService(dbFactory, NullLogger<TenantProvisioningService>.Instance));
        builder.Services.AddSingleton(Mock.Of<IPasswordHasher>());
        builder.Services.AddSingleton(serviceProvider => new IdentityAccountAuthenticationService(
            dbFactory, serviceProvider.GetRequiredService<IPasswordHasher>()));
        builder.Services.AddScoped(serviceProvider => new MobileRequestAuthorizer(
            dbFactory,
            serviceProvider.GetRequiredService<IdentityAccountAuthenticationService>(),
            serviceProvider.GetRequiredService<TenantFeatureEntitlementService>()));
        builder.Services.AddAuthentication("MobileBearer")
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, MobileTestAuthHandlerCoverageS07>("MobileBearer", _ => { });
        builder.Services.AddAuthorization(options => options.AddPolicy("MobileBearer", policy =>
            policy.AddAuthenticationSchemes("MobileBearer").RequireAuthenticatedUser()));

        var app = builder.Build();
        MapSegments(app);
        await app.StartAsync();

        var host = new MobilePlatformHostCoverageS07(app, dbFactory, buildingStore, audit);
        await host.SeedSuperAdminAsync();
        return host;
    }

    /// <summary>Configures the request identity headers used by the test authentication handler.</summary>
    public void SignIn(string role, Guid? accountId = null, string? email = null,
        string? securityStamp = null, bool impersonated = false)
    {
        Client.DefaultRequestHeaders.Remove("X-Test-Role");
        Client.DefaultRequestHeaders.Remove("X-Test-UserId");
        Client.DefaultRequestHeaders.Remove("X-Test-Email");
        Client.DefaultRequestHeaders.Remove("X-Test-SecurityStamp");
        Client.DefaultRequestHeaders.Remove("X-Test-Impersonated");
        Client.DefaultRequestHeaders.Add("X-Test-Role", role);
        Client.DefaultRequestHeaders.Add("X-Test-UserId", (accountId ?? SuperAdminAccountId).ToString("D"));
        Client.DefaultRequestHeaders.Add("X-Test-Email", email ?? SuperAdminEmail);
        Client.DefaultRequestHeaders.Add("X-Test-SecurityStamp", securityStamp ?? SuperAdminStamp);
        if (impersonated) Client.DefaultRequestHeaders.Add("X-Test-Impersonated", "true");
    }

    /// <summary>Signs in as the seeded platform SuperAdmin that passes authorization checks.</summary>
    public void SignInAsSuperAdmin() => SignIn("superadmin");

    /// <summary>Creates a new InMemory database context for arranging scenario data.</summary>
    public AppDbContext NewDbContext() => DbFactory.CreateDbContext();

    private static void MapSegments(WebApplication app)
    {
        // Map only the six S07 mobile-platform segments so the host does not need
        // every service used by the rest of the mobile API.
        foreach (var methodName in new[]
                 {
                     "MapPlatformBuildingsEndpoints8", "MapPlatformEndpoints9",
                     "MapPlansEndpoints13", "MapPlatformBuildingsEndpoints15",
                     "MapTenantsEndpoints16", "MapPlatformEndpoints17"
                 })
        {
            var method = typeof(MobileApiRegistration).GetMethod(
                methodName, System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)
                ?? throw new InvalidOperationException("Missing mapping method " + methodName);
            method.Invoke(null, new object?[] { app });
        }
    }

    private async Task SeedSuperAdminAsync()
    {
        SuperAdminIdentityPolicy.Configure(SuperAdminEmail);
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using var db = NewDbContext();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "S07 SuperAdmin", CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            NormalizedEmail = SuperAdminEmail.ToUpperInvariant(),
            SecurityStamp = SuperAdminStamp, CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "superadmin", DisplayName = "SuperAdmin", IsSystemRole = true, IsActive = true
        });
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = "superadmin", PermissionKey = "buildings.manage", Effect = 1
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
            ScopeType = 0, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
        SuperAdminAccountId = accountId;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await _app.DisposeAsync();
    }
}
