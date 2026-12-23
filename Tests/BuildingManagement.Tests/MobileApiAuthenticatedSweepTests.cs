using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Sweeps every protected GET endpoint of the mobile API with the seeded accounts:
/// whatever the authorization outcome (200, 400, 403 or 404), the endpoint must never
/// crash with a 5xx for a well-formed request.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileApiAuthenticatedSweepTests
{
    private const string DeviceId = "integration-device-sweep";
    private static readonly Regex Parameter = new(@"\{([^}:]+)(?::([^}]+))?\}", RegexOptions.Compiled);

    private static async Task<string> SignInAsync(IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        if (document.RootElement.TryGetProperty("accessToken", out var token) &&
            !string.IsNullOrWhiteSpace(token.GetString()))
            return token.GetString()!;

        var challenge = document.RootElement.GetProperty("mfaChallengeToken").GetString();
        var code = BuildingManagementMvc.Services.TotpAuthenticator.GenerateCode(
            E2EDatabaseSeeder.SuperAdminTotpSecret, DateTimeOffset.UtcNow);
        var verify = await client.PostAsJsonAsync("/api/v1/mobile/auth/mfa/verify", new
        {
            challengeToken = challenge,
            code,
            deviceId = DeviceId
        });
        var verifyBody = await verify.Content.ReadAsStringAsync();
        Assert.True(verify.StatusCode == HttpStatusCode.OK, verifyBody);
        using var verifyDocument = JsonDocument.Parse(verifyBody);
        return verifyDocument.RootElement.GetProperty("accessToken").GetString()!;
    }

    private static string BuildPath(RouteEndpoint endpoint)
    {
        return Parameter.Replace(endpoint.RoutePattern.RawText ?? "", match =>
        {
            var constraint = match.Groups[2].Value;
            if (constraint.Contains("guid", StringComparison.OrdinalIgnoreCase))
                return Guid.NewGuid().ToString();
            if (constraint.Contains("int", StringComparison.OrdinalIgnoreCase))
                return "1";
            return "x";
        });
    }

    [SqlServerFact]
    public async Task No_protected_get_endpoint_crashes_for_the_seeded_accounts()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();

        var endpoints = factory.Services.GetRequiredService<EndpointDataSource>().Endpoints
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile", StringComparison.OrdinalIgnoreCase) == true)
            .Where(endpoint => endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAuthorizeData>() is not null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>() is null)
            .Where(endpoint => endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains("GET") == true)
            .ToList();
        Assert.NotEmpty(endpoints);

        var tokens = new Dictionary<string, string>
        {
            ["admin"] = await SignInAsync(factory, "01000000088"),
            ["resident"] = await SignInAsync(factory, "01000000099"),
            ["superadmin"] = await SignInAsync(factory, "superadmin@example.invalid")
        };

        var failures = new List<string>();
        foreach (var (actor, token) in tokens)
        {
            var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
            foreach (var endpoint in endpoints)
            {
                // Minimal APIs require their non-nullable query parameters; unknown
                // parameters are ignored, so one standard suffix satisfies every endpoint.
                var path = BuildPath(endpoint) +
                    "?page=1&pageSize=20&missingOnly=false&token=x&resource=index.m3u8";
                var response = await client.GetAsync(path);
                if ((int)response.StatusCode >= 500)
                    failures.Add($"{actor} GET {path} -> {(int)response.StatusCode}");
            }
        }

        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
