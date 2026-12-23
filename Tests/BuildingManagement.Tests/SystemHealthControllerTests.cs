using System.Reflection;
using System.Security.Claims;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers SystemHealthController: the administrator role guards declared on the
/// controller, the explicit permission filter, and the health/process model that
/// Index builds for the view (Index is the only action and has no JSON branch).
/// </summary>
public sealed class SystemHealthControllerTests
{
    private static readonly DateTimeOffset Now = new(2030, 1, 2, 3, 4, 5, TimeSpan.Zero);

    // ------------------------------------------------------------------
    // Role guards declared on the controller / action
    // ------------------------------------------------------------------

    [Fact]
    public void Controller_IsRestrictedToAdministratorRoles()
    {
        var authorize = typeof(SystemHealthController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorize);
        var roles = (authorize!.Roles ?? "")
            .Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .OrderBy(role => role, StringComparer.Ordinal);
        Assert.Equal(new[] { "admin", "superadmin" }, roles);
    }

    [Fact]
    public void Controller_RequiresTheViewSystemHealthPermission()
    {
        var permission = typeof(SystemHealthController).GetCustomAttribute<AdminPermissionAttribute>();

        Assert.NotNull(permission);
        Assert.Equal(AdminPermissions.ViewSystemHealth, permission!.Permission);
    }

    [Fact]
    public void Controller_DisablesResponseCaching()
    {
        var cache = typeof(SystemHealthController).GetCustomAttribute<ResponseCacheAttribute>();

        Assert.NotNull(cache);
        Assert.True(cache!.NoStore);
        Assert.Equal(ResponseCacheLocation.None, cache.Location);
    }

    [Fact]
    public void Index_IsAGetActionLimitedByTheLookupPolicy()
    {
        var index = typeof(SystemHealthController).GetMethod(nameof(SystemHealthController.Index))!;

        Assert.NotNull(index.GetCustomAttribute<HttpGetAttribute>());
        Assert.Null(index.GetCustomAttribute<AllowAnonymousAttribute>());
        Assert.Equal("lookup", index.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    // ------------------------------------------------------------------
    // AdminPermission filter behaviour
    // ------------------------------------------------------------------

    [Fact]
    public async Task PermissionFilter_ChallengesAnonymousUsers()
    {
        var context = CreateAuthorizationContext(CreatePrincipal(role: null));

        await new AdminPermissionAttribute(AdminPermissions.ViewSystemHealth).OnAuthorizationAsync(context);

        Assert.IsType<ChallengeResult>(context.Result);
    }

    [Fact]
    public async Task PermissionFilter_ForbidsResidentsEvenWithThePermissionClaim()
    {
        var context = CreateAuthorizationContext(CreatePrincipal("resident", AdminPermissions.ViewSystemHealth));

        await new AdminPermissionAttribute(AdminPermissions.ViewSystemHealth).OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("superadmin")]
    public async Task PermissionFilter_ForbidsAdministratorsWithoutThePermissionClaim(string role)
    {
        var context = CreateAuthorizationContext(CreatePrincipal(role));

        await new AdminPermissionAttribute(AdminPermissions.ViewSystemHealth).OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
        Assert.Equal("PermissionDenied",
            Assert.IsType<string>(context.HttpContext.Items["AccessDeniedReason"]));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("superadmin")]
    public async Task PermissionFilter_AllowsAdministratorsWithThePermissionClaim(string role)
    {
        var context = CreateAuthorizationContext(CreatePrincipal(role, AdminPermissions.ViewSystemHealth));

        await new AdminPermissionAttribute(AdminPermissions.ViewSystemHealth).OnAuthorizationAsync(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public async Task PermissionFilter_ForbidsADifferentPermissionClaim()
    {
        var context = CreateAuthorizationContext(CreatePrincipal("admin", AdminPermissions.ViewAuditLogBuilding));

        await new AdminPermissionAttribute(AdminPermissions.ViewSystemHealth).OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
    }

    // ------------------------------------------------------------------
    // Index: health report, ordering and process metrics
    // ------------------------------------------------------------------

    [Fact]
    public async Task Index_ReturnsTheViewWithTheReportAndProcessMetrics()
    {
        var healthChecks = CreateHealthChecks(
            ("zeta", new StubHealthCheck(HealthStatus.Healthy), new[] { "b", "a" }),
            ("alpha", new StubHealthCheck(HealthStatus.Degraded), Array.Empty<string>()));

        var result = await CreateController(healthChecks, "admin").Index(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<SystemHealthViewModel>(view.Model);

        Assert.Equal(Now, model.CheckedAtUtc);
        Assert.Equal("Degraded", model.OverallStatus);
        Assert.True(model.TotalDuration >= TimeSpan.Zero);

        Assert.Equal(new[] { "alpha", "zeta" }, model.Checks.Select(check => check.Name));
        Assert.Equal("Degraded", model.Checks[0].Status);
        Assert.Equal("Healthy", model.Checks[1].Status);
        Assert.Empty(model.Checks[0].Tags);
        Assert.Equal(new[] { "a", "b" }, model.Checks[1].Tags);
        Assert.All(model.Checks, check => Assert.True(check.Duration >= TimeSpan.Zero));

        Assert.NotEqual(default(DateTimeOffset), model.ProcessStartedAtUtc);
        Assert.True(model.WorkingSetBytes > 0);
        Assert.True(model.PrivateMemoryBytes > 0);
        Assert.True(model.ManagedMemoryBytes > 0);
        Assert.True(model.ThreadCount >= 0);
        Assert.True(model.HandleCount >= 0);
    }

    [Fact]
    public async Task Index_WithNoRegisteredChecks_ReportsHealthyAndAnEmptyList()
    {
        var result = await CreateController(CreateHealthChecks(), "admin").Index(CancellationToken.None);

        var model = Assert.IsType<SystemHealthViewModel>(Assert.IsType<ViewResult>(result).Model);

        Assert.Equal("Healthy", model.OverallStatus);
        Assert.Empty(model.Checks);
    }

    [Fact]
    public async Task Index_WithAnUnhealthyCheck_ReportsTheAggregateUnhealthyStatus()
    {
        var healthChecks = CreateHealthChecks(
            ("database", new StubHealthCheck(HealthStatus.Unhealthy), new[] { "ready" }));

        var result = await CreateController(healthChecks, "admin").Index(CancellationToken.None);

        var model = Assert.IsType<SystemHealthViewModel>(Assert.IsType<ViewResult>(result).Model);
        Assert.Equal("Unhealthy", model.OverallStatus);
        var check = Assert.Single(model.Checks);
        Assert.Equal("database", check.Name);
        Assert.Equal("Unhealthy", check.Status);
        Assert.Equal(new[] { "ready" }, check.Tags);
    }

    [Fact]
    public async Task Index_PassesTheCancellationTokenToTheHealthChecks()
    {
        CancellationToken captured = default;
        using var source = new CancellationTokenSource();
        var healthChecks = CreateHealthChecks(
            ("probe", new StubHealthCheck(HealthStatus.Healthy, token => captured = token), Array.Empty<string>()));

        await CreateController(healthChecks, "admin").Index(source.Token);

        Assert.True(captured.CanBeCanceled);
    }

    // ------------------------------------------------------------------
    // Index: CanViewAuditTrail flag
    // ------------------------------------------------------------------

    [Theory]
    [InlineData("superadmin", null, true)]
    [InlineData("admin", AdminPermissions.ViewAuditLogBuilding, true)]
    [InlineData("admin", null, false)]
    [InlineData("admin", AdminPermissions.ViewSystemHealth, false)]
    public async Task Index_ExposesTheAuditTrailLinkOnlyWhenTheUserMaySeeIt(
        string role, string? permission, bool expected)
    {
        var result = await CreateController(CreateHealthChecks(), role, permission)
            .Index(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(expected, Assert.IsType<bool>(view.ViewData["CanViewAuditTrail"]));
    }

    // ------------------------------------------------------------------
    // Helpers
    // ------------------------------------------------------------------

    private static SystemHealthController CreateController(
        HealthCheckService healthChecks, string role, string? permission = null)
    {
        var httpContext = new DefaultHttpContext
        {
            User = CreatePrincipal(role, permission is null ? Array.Empty<string>() : new[] { permission })
        };
        return new SystemHealthController(healthChecks, new FixedTimeProvider(Now))
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
    }

    private static AuthorizationFilterContext CreateAuthorizationContext(ClaimsPrincipal user)
    {
        var httpContext = new DefaultHttpContext { User = user };
        var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
        return new AuthorizationFilterContext(actionContext, new List<IFilterMetadata>());
    }

    private static ClaimsPrincipal CreatePrincipal(string? role, params string[] permissions)
    {
        var claims = new List<Claim>();
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        claims.AddRange(permissions.Select(permission => new Claim("perm", permission)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, role is null ? null : "TestAuth"));
    }

    /// <summary>Builds the real health check service over in-memory registrations.</summary>
    private static HealthCheckService CreateHealthChecks(
        params (string Name, IHealthCheck Check, string[] Tags)[] registrations)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        var builder = services.AddHealthChecks();
        foreach (var (name, check, tags) in registrations)
            builder.AddCheck(name, check, tags: tags);
        return services.BuildServiceProvider().GetRequiredService<HealthCheckService>();
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }

    private sealed class StubHealthCheck(HealthStatus status, Action<CancellationToken>? onCheck = null) : IHealthCheck
    {
        public Task<HealthCheckResult> CheckHealthAsync(
            HealthCheckContext context, CancellationToken cancellationToken = default)
        {
            onCheck?.Invoke(cancellationToken);
            return Task.FromResult(status switch
            {
                HealthStatus.Healthy => HealthCheckResult.Healthy(),
                HealthStatus.Degraded => HealthCheckResult.Degraded(),
                _ => HealthCheckResult.Unhealthy()
            });
        }
    }
}
