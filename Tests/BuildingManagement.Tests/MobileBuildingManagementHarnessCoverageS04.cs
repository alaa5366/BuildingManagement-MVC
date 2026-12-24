using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// In-memory host for the S04 mobile building-management coverage tests. It maps the
/// mobile API into a minimal application, resolves the building-management endpoint
/// delegates and seeds a tenant-scoped admin context so the handlers' authorization,
/// validation and success branches can be exercised without SQL Server.
/// </summary>
internal sealed class MobileBuildingManagementHarnessCoverageS04 : IAsyncDisposable
{
    internal const string BuildingId = "bld-s04";
    internal const string FloorId = "flr-s04";
    internal const string ApartmentId = "apt-s04";
    internal const string TargetApartmentId = "apt-s04-target";
    internal const string SecurityStamp = "s04-security-stamp";

    internal static readonly Guid AccountId = Guid.Parse("11111111-1111-1111-1111-111111111111");
    internal static readonly Guid TenantId = Guid.Parse("22222222-2222-2222-2222-222222222222");
    internal static readonly Guid PersonId = Guid.Parse("33333333-3333-3333-3333-333333333333");

    private static readonly JsonSerializerOptions WebJson = new(JsonSerializerDefaults.Web);

    private readonly WebApplication _app;
    private readonly Dictionary<(string Method, string Route), RouteEndpoint> _endpoints;

    private MobileBuildingManagementHarnessCoverageS04(
        WebApplication app,
        TestDbContextFactoryCoverageS04 dbFactory,
        FakeBuildingSqlStoreCoverageS04 buildingStore,
        RecordingAuditLoggerCoverageS04 audit)
    {
        _app = app;
        DbFactory = dbFactory;
        BuildingStore = buildingStore;
        Audit = audit;
        _endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText is not null)
            .ToDictionary(
                endpoint => (endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods[0],
                    endpoint.RoutePattern.RawText!),
                endpoint => endpoint);
    }

    internal TestDbContextFactoryCoverageS04 DbFactory { get; }
    internal FakeBuildingSqlStoreCoverageS04 BuildingStore { get; }
    internal RecordingAuditLoggerCoverageS04 Audit { get; }

    /// <summary>Builds a claims principal. Anonymous principals have no authenticated identity.</summary>
    internal static ClaimsPrincipal CreatePrincipal(
        string role = "admin", bool impersonated = false, bool authenticated = true)
    {
        if (!authenticated) return new ClaimsPrincipal(new ClaimsIdentity());
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, AccountId.ToString("D")),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Name, "S04 Admin"),
            new("securityStamp", SecurityStamp),
            new("building_id", BuildingId),
            new("tenant_id", TenantId.ToString("D"))
        };
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }

    internal static async Task<MobileBuildingManagementHarnessCoverageS04> CreateAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("mobile-bm-s04-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var dbFactory = new TestDbContextFactoryCoverageS04(options);
        var buildingStore = new FakeBuildingSqlStoreCoverageS04();
        var audit = new RecordingAuditLoggerCoverageS04();

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddAuthentication("Test")
            .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions,
                MobileCoverageTestAuthHandlerCoverageS04>("Test", _ => { });
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(dbFactory);
        builder.Services.AddSingleton<IAuditLogger>(audit);
        var identity = new IdentityAccountAuthenticationService(dbFactory, new BcryptPasswordHasher());
        var entitlements = new TenantFeatureEntitlementService(dbFactory);
        builder.Services.AddSingleton(identity);
        builder.Services.AddSingleton(entitlements);
        builder.Services.AddSingleton(new MobileRequestAuthorizer(dbFactory, identity, entitlements));
        builder.Services.AddSingleton(new BuildingsService(buildingStore));
        builder.Services.AddSingleton(new TargetNotificationsService(dbFactory));
        builder.Services.AddSingleton(new WalletService());
        builder.Services.AddSingleton(new ResidentsService(dbFactory, audit, new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance));

        var app = builder.Build();
        // Map only the S04 segment so the test host does not need the services of every
        // other mobile endpoint. The registration method is private by design.
        var mapSegment = typeof(MobileApiRegistration).GetMethod(
            "MapBuildingManagementEndpoints3", BindingFlags.NonPublic | BindingFlags.Static)
            ?? throw new InvalidOperationException("MapBuildingManagementEndpoints3 was not found.");
        mapSegment.Invoke(null, [app]);

        var harness = new MobileBuildingManagementHarnessCoverageS04(app, dbFactory, buildingStore, audit);
        await harness.SeedAuthorizationAsync();
        return harness;
    }

    private async Task SeedAuthorizationAsync()
    {
        await using var db = DbFactory.CreateDbContext();
        var now = DateTime.UtcNow;
        db.Tenants.Add(new TenantEntity
        {
            TenantId = TenantId, TenantKey = "S04", Name = "S04 tenant",
            Status = TenantStatus.Active, CreatedAtUtc = now
        });
        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId, BuildingNumber = "S04-1", Name = "S04 Building", TenantId = TenantId
        });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = FloorId, Label = "S04 floor", SortOrder = 1 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, FloorId = FloorId, Number = 1, Owner = "Owner"
        });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = TargetApartmentId, FloorId = FloorId, Number = 2, Owner = "Owner 2"
        });
        db.Persons.Add(new PersonEntity { PersonId = PersonId, DisplayName = "S04 Admin", CreatedAtUtc = now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = AccountId, PersonId = PersonId, AccountStatus = 1,
            SecurityStamp = SecurityStamp, CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "admin", DisplayName = "Administrator", IsActive = true
        });
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = "admin", PermissionKey = AdminPermissions.ManageResidents, Effect = 1
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = AccountId, RoleKey = "admin",
            ScopeType = 1, ScopeBuildingId = BuildingId,
            ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
        });
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(), TenantId = TenantId, AccountId = AccountId,
            Role = TenantMembershipRole.Administrator, Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now, JoinedAtUtc = now
        });
        var planId = Guid.NewGuid();
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = Guid.NewGuid(), TenantId = TenantId, PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Monthly, Status = SubscriptionStatus.Active,
            PriceAmount = 100m, CurrencyCode = "EGP", StartedAtUtc = now,
            CurrentPeriodStartUtc = now.AddDays(-1), CurrentPeriodEndUtc = now.AddDays(29),
            CreatedAtUtc = now
        });
        db.PlanFeatures.Add(new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "building_management", IsEnabled = true
        });
        db.PlanFeatures.Add(new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(), PlanId = planId, FeatureKey = "resident_management", IsEnabled = true
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Invokes one mapped endpoint delegate directly with a synthesized HTTP context.</summary>
    internal async Task<(int Status, string Body)> InvokeAsync(
        string method,
        string route,
        object? body = null,
        ClaimsPrincipal? user = null,
        IReadOnlyDictionary<string, string>? routeValues = null)
    {
        var endpoint = _endpoints[(method, route)];
        await using var scope = _app.Services.CreateAsyncScope();
        var context = new DefaultHttpContext { RequestServices = scope.ServiceProvider };
        context.Request.Method = method;
        context.Request.Path = route;
        context.User = user ?? CreatePrincipal();
        if (routeValues is not null)
            foreach (var (key, value) in routeValues)
                context.Request.RouteValues[key] = value;
        if (body is not null)
        {
            var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(body, WebJson));
            context.Request.ContentType = "application/json";
            context.Request.Body = new MemoryStream(bytes);
            context.Request.ContentLength = bytes.Length;
            context.Features.Set<Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature>(
                new MobileCoverageBodyDetectionFeatureCoverageS04());
        }

        var responseStream = new MemoryStream();
        context.Response.Body = responseStream;
        await endpoint.RequestDelegate!(context);
        responseStream.Position = 0;
        return (context.Response.StatusCode, await new StreamReader(responseStream).ReadToEndAsync());
    }

    public async ValueTask DisposeAsync() => await _app.DisposeAsync();
}

/// <summary>Minimal authentication handler so Forbid/Challenge results can execute in delegate tests.</summary>
internal sealed class MobileCoverageTestAuthHandlerCoverageS04(
    Microsoft.Extensions.Options.IOptionsMonitor<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions> options,
    Microsoft.Extensions.Logging.ILoggerFactory logger,
    System.Text.Encodings.Web.UrlEncoder encoder)
    : Microsoft.AspNetCore.Authentication.AuthenticationHandler<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions>(
        options, logger, encoder)
{
    protected override Task<Microsoft.AspNetCore.Authentication.AuthenticateResult> HandleAuthenticateAsync() =>
        Task.FromResult(Microsoft.AspNetCore.Authentication.AuthenticateResult.NoResult());
}
