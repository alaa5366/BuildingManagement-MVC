using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>Additional web-page integration checks for role separation.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class AdminWebIntegrationTests_ext
{
    [SqlServerFact]
    public async Task Resident_account_cannot_open_admin_pages()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(
            factory, E2EDatabaseSeeder.Phone, E2EDatabaseSeeder.Pin, "resident:");

        var response = await client.GetAsync("/AdminHome");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
