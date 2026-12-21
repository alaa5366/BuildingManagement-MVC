using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>End-to-end smoke tests through the ASP.NET Core pipeline (TestServer).</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class WebApplicationSmokeTests
{
    [SqlServerFact]
    public async Task SignInPage_IsServedWithCspNonce()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/Account/UnifiedLogin");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("name=\"Identifier\"", html);
        Assert.Contains("nonce=", html);

        var csp = response.Headers.GetValues("Content-Security-Policy").Single();
        Assert.Contains("style-src-elem", csp);
        Assert.DoesNotContain("unsafe-hashes", csp);
    }

    [SqlServerFact]
    public async Task LivenessEndpoint_IsHealthy()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/health/live");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
