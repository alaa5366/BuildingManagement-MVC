using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Json;

namespace BuildingManagement.Tests;

/// <summary>Additional integration checks for the JWT-protected mobile API.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileApiIntegrationTests_ext
{
    [SqlServerFact]
    public async Task Login_with_a_wrong_credential_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var response = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier = "01000000099",
            credential = "000000",
            deviceId = "integration-device-ext"
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Protected_endpoint_without_a_token_is_unauthorized()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient();

        var response = await client.GetAsync("/api/v1/mobile/auth/me");

        Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound,
            "Expected the endpoint to reject anonymous access, got " + (int)response.StatusCode);
    }
}
