using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>Web-page integration tests that sign in as the seeded building administrator.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class AdminWebIntegrationTests
{
    [SqlServerFact]
    public async Task Admin_pages_render_after_sign_in()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000088", E2EDatabaseSeeder.Pin);

        foreach (var path in new[]
        {
            "/AdminHome", "/AdminApts", "/AdminResidents", "/Wallet", "/Expenses",
            "/Revenues", "/Categories", "/Polls", "/Maintenance", "/Notifications",
            "/Reports", "/Dvrs", "/Settings/Building"
        })
        {
            var response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK,
                path + " returned " + (int)response.StatusCode);
        }

        // The permission matrix is a platform SuperAdmin page, not a building-admin one.
        var permissions = await client.GetAsync("/Permissions");
        Assert.Equal(HttpStatusCode.Forbidden, permissions.StatusCode);
    }
}
