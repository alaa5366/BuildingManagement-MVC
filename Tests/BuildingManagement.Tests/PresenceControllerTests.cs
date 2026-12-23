using System.Reflection;
using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class PresenceControllerTests
{
    private const string BuildingId = "building-1";
    private const string OtherBuildingId = "building-2";
    private const string ApartmentId = "apt-12";
    private const string UserId = "user-1";

    private readonly DbContextOptions<AppDbContext> _options;

    public PresenceControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    // ============================================================
    // Heartbeat guards
    // ============================================================

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task Heartbeat_WithoutUsableNameIdentifier_ReturnsNotAuthenticated(string? userId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Role, "resident"),
            new("buildingId", BuildingId)
        };
        if (userId is not null)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, userId));

        var result = await CreateController(claims.ToArray()).Heartbeat();

        var payload = Payload(Assert.IsType<JsonResult>(result).Value);
        Assert.False(payload.GetProperty("success").GetBoolean());
        Assert.Equal("not-authenticated", payload.GetProperty("error").GetString());

        await using var db = new AppDbContext(_options);
        Assert.Empty(await db.PresenceSessions.ToListAsync());
        Assert.Empty(await db.PresenceHeartbeats.ToListAsync());
    }

    // ============================================================
    // Heartbeat happy paths
    // ============================================================

    [Fact]
    public async Task Heartbeat_WithFullScopeClaims_RecordsSessionAndHeartbeat()
    {
        var result = await CreateController(
            new Claim(ClaimTypes.NameIdentifier, UserId),
            new Claim(ClaimTypes.Role, "resident"),
            new Claim("buildingId", BuildingId),
            new Claim("apartmentId", ApartmentId)).Heartbeat();

        var payload = Payload(Assert.IsType<JsonResult>(result).Value);
        Assert.True(payload.GetProperty("success").GetBoolean());
        Assert.True(payload.GetProperty("ts").GetInt64() > 0);

        await using var db = new AppDbContext(_options);
        var session = Assert.Single(await db.PresenceSessions.ToListAsync());
        Assert.Equal($"{BuildingId}_{ApartmentId}", session.LegacyUid);
        Assert.Equal(BuildingId, session.BuildingId);
        Assert.Equal(ApartmentId, session.ApartmentId);
        Assert.Equal((byte)0, session.Status);
        Assert.Null(session.EndedAtUtc);
        Assert.Equal(1, await db.PresenceHeartbeats.CountAsync());
    }

    [Theory]
    [InlineData(BuildingId, null)]
    [InlineData(null, ApartmentId)]
    [InlineData(null, null)]
    public async Task Heartbeat_WithoutBothScopeClaims_UsesTheUserDocumentId(string? buildingId, string? apartmentId)
    {
        var claims = new List<Claim> { new(ClaimTypes.NameIdentifier, UserId) };
        if (buildingId is not null)
            claims.Add(new Claim("buildingId", buildingId));
        if (apartmentId is not null)
            claims.Add(new Claim("apartmentId", apartmentId));

        var result = await CreateController(claims.ToArray()).Heartbeat();

        Assert.True(Payload(Assert.IsType<JsonResult>(result).Value).GetProperty("success").GetBoolean());

        await using var db = new AppDbContext(_options);
        var session = Assert.Single(await db.PresenceSessions.ToListAsync());
        Assert.Equal(UserId, session.LegacyUid);
        Assert.Equal(buildingId, session.BuildingId);
        Assert.Equal(apartmentId, session.ApartmentId);
    }

    [Fact]
    public async Task Heartbeat_ScopesPresenceToTheBuildingClaim()
    {
        var service = CreateService();
        var controller = CreateController(
            service,
            new Claim(ClaimTypes.NameIdentifier, UserId),
            new Claim("buildingId", OtherBuildingId),
            new Claim("apartmentId", ApartmentId));

        await controller.Heartbeat();

        Assert.Equal(0, await service.GetOnlineCountAsync(BuildingId));
        Assert.Equal(1, await service.GetOnlineCountAsync(OtherBuildingId));
    }

    [Fact]
    public async Task Heartbeat_CalledTwiceForTheSameUser_ReusesTheSession()
    {
        var service = CreateService();
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, UserId),
            new Claim("buildingId", BuildingId),
            new Claim("apartmentId", ApartmentId)
        };

        await CreateController(service, claims).Heartbeat();
        await CreateController(service, claims).Heartbeat();

        await using var db = new AppDbContext(_options);
        Assert.Equal(1, await db.PresenceSessions.CountAsync());
        Assert.Equal(2, await db.PresenceHeartbeats.CountAsync());
    }

    // ============================================================
    // Action / controller metadata guards
    // ============================================================

    [Fact]
    public void Controller_RequiresAuthentication()
    {
        Assert.NotNull(typeof(PresenceController).GetCustomAttribute<AuthorizeAttribute>());
    }

    [Fact]
    public void Controller_RequiresThePresencePlanFeature()
    {
        var attribute = Assert.Single(typeof(PresenceController).GetCustomAttributes<PlanFeatureAttribute>());
        var feature = Assert.IsType<string>(Assert.Single(attribute.Arguments!));
        Assert.Equal("presence", feature);
    }

    [Fact]
    public void Heartbeat_AcceptsPostOnly()
    {
        var method = typeof(PresenceController).GetMethod(nameof(PresenceController.Heartbeat))!;
        Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
    }

    [Fact]
    public void Heartbeat_IgnoresAntiforgeryTokens()
    {
        var method = typeof(PresenceController).GetMethod(nameof(PresenceController.Heartbeat))!;
        Assert.NotNull(method.GetCustomAttribute<IgnoreAntiforgeryTokenAttribute>());
    }

    // ============================================================
    // Presence plan gate (wrong / missing building scope)
    // ============================================================

    [Fact]
    public async Task PresencePlanGate_ForbidsAUserWithoutABuildingClaim()
    {
        var context = AuthorizationContext(Principal(new Claim(ClaimTypes.Role, "admin")));

        await CreatePresenceGate().OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
        Assert.Equal("PermissionDenied", context.HttpContext.Items["AccessDeniedReason"]);
    }

    [Fact]
    public async Task PresencePlanGate_ForbidsARouteBuildingIdThatDiffersFromTheSignedClaim()
    {
        var context = AuthorizationContext(Principal(
            new Claim("buildingId", BuildingId),
            new Claim(ClaimTypes.Role, "admin")));
        context.RouteData.Values["buildingId"] = OtherBuildingId;

        await CreatePresenceGate().OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
    }

    [Fact]
    public async Task PresencePlanGate_ForbidsAQueryBuildingIdThatDiffersFromTheSignedClaim()
    {
        var context = AuthorizationContext(Principal(
            new Claim("buildingId", BuildingId),
            new Claim(ClaimTypes.Role, "admin")));
        context.HttpContext.Request.QueryString = new QueryString($"?buildingId={OtherBuildingId}");

        await CreatePresenceGate().OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
    }

    // ============================================================
    // Helpers
    // ============================================================

    private PresenceService CreateService() =>
        new(new TestDbContextFactory(_options), NullLogger<PresenceService>.Instance);

    private PresenceController CreateController(params Claim[] claims) =>
        CreateController(CreateService(), claims);

    private static PresenceController CreateController(PresenceService presence, params Claim[] claims)
    {
        return new PresenceController(presence, NullLogger<PresenceController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = Principal(claims) }
            }
        };
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "TestAuth"));

    private static JsonElement Payload(object? value) => JsonSerializer.SerializeToElement(value);

    private PlanFeatureAuthorizationFilter CreatePresenceGate()
    {
        var factory = new TestDbContextFactory(_options);
        return new PlanFeatureAuthorizationFilter(
            "presence", new TenantFeatureEntitlementService(factory), factory);
    }

    private static AuthorizationFilterContext AuthorizationContext(ClaimsPrincipal user)
    {
        var httpContext = new DefaultHttpContext { User = user };
        var actionContext = new ActionContext(
            httpContext,
            new RouteData(),
            new ActionDescriptor(),
            new ModelStateDictionary());
        return new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
