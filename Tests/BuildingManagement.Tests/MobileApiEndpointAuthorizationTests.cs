using System.Net;
using System.Text.RegularExpressions;
using BuildingManagement.SqlServerIntegration;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Sweeps every mapped mobile endpoint: an endpoint that declares authorization must
/// reject an anonymous request, and the set of anonymous mobile endpoints must stay an
/// explicit, reviewed allow-list. New endpoints are covered automatically.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileApiEndpointAuthorizationTests
{
    // Endpoints that are intentionally anonymous (sign-in, MFA step, public info/health,
    // public QR verification and download surfaces). Adding one here is a reviewed decision.
    private static readonly string[] AnonymousAllowList =
    [
        "/api/v1/mobile/info",
        "/api/v1/mobile/health/ready",
        "/api/v1/mobile/auth/login",
        "/api/v1/mobile/auth/mfa/verify",
        "/api/v1/mobile/auth/refresh",
        "/api/v1/mobile/auth/logout",   // revokes the refresh token supplied in the body; no bearer needed
        "/api/v1/mobile/media/stream"   // validates a signed stream token itself (HLS players cannot send a bearer header)
    ];

    private static readonly Regex Parameter = new(@"\{([^}:]+)(?::([^}]+))?\}", RegexOptions.Compiled);

    private static string BuildPath(RouteEndpoint endpoint)
    {
        var raw = endpoint.RoutePattern.RawText ?? "";
        return Parameter.Replace(raw, match =>
        {
            var constraint = match.Groups[2].Value;
            if (constraint.Contains("guid", StringComparison.OrdinalIgnoreCase))
                return Guid.NewGuid().ToString();
            if (constraint.Contains("int", StringComparison.OrdinalIgnoreCase))
                return "1";
            return "x";
        });
    }

    private static string? MobilePath(RouteEndpoint endpoint)
    {
        var raw = endpoint.RoutePattern.RawText;
        return raw is not null && raw.StartsWith("/api/v1/mobile", StringComparison.OrdinalIgnoreCase)
            ? raw
            : null;
    }

    [SqlServerFact]
    public async Task There_are_mobile_endpoints_to_sweep()
    {
        await using var factory = new IntegrationAppFactory();
        _ = factory.CreateClient();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => MobilePath(endpoint) is not null)
            .ToList();

        Assert.NotEmpty(endpoints);
    }

    [SqlServerFact]
    public async Task Every_protected_mobile_endpoint_rejects_anonymous_requests()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => MobilePath(endpoint) is not null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is not null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>() is null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .ToList();
        Assert.NotEmpty(endpoints);

        var failures = new List<string>();
        foreach (var endpoint in endpoints)
        {
            var path = BuildPath(endpoint);
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.Unauthorized)
                failures.Add($"{path} returned {(int)response.StatusCode} instead of 401");
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    [SqlServerFact]
    public async Task Mobile_endpoints_without_authorization_are_explicitly_allow_listed()
    {
        await using var factory = new IntegrationAppFactory();
        _ = factory.CreateClient();

        var anonymous = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => MobilePath(endpoint) is not null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<IAuthorizeData>() is null)
            .Select(endpoint => MobilePath(endpoint)!)
            .Distinct()
            .Where(path => !AnonymousAllowList.Contains(path))
            .ToList();

        Assert.True(anonymous.Count == 0,
            "These mobile endpoints are anonymous without being allow-listed:" + Environment.NewLine +
            string.Join(Environment.NewLine, anonymous));
    }
}
