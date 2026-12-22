using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>Additional web-page integration checks for resident access.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class ResidentWebIntegrationTests_ext
{
    [SqlServerFact]
    public async Task Anonymous_requests_are_redirected_to_the_login_page()
    {
        await using var factory = new IntegrationAppFactory();
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var response = await client.GetAsync("/ResidentHome");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains("/Account/LoginChoice", response.Headers.Location!.ToString());
    }

    [SqlServerFact]
    public async Task Resident_can_open_the_resident_home_page()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(
            factory, E2EDatabaseSeeder.Phone, E2EDatabaseSeeder.Pin, "resident:");

        var response = await client.GetAsync("/ResidentHome");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}
