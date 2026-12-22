using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>Web-page integration tests that sign in as the seeded resident.</summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class ResidentWebIntegrationTests
{
    [SqlServerFact]
    public async Task Resident_pages_render_after_sign_in()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000099", E2EDatabaseSeeder.Pin, "resident:");
        await WebSignIn.AssertSignedInAsync(client, "/ResidentHome");

        foreach (var path in new[]
        {
            "/ResidentHome", "/ResidentWallet", "/Settings/Own",
            "/Notifications", "/ResidentPolls", "/ResidentMaintenance", "/Help",
            "/Account/ChangePin",
            "/ResidentWallet?allMonths=true",
            "/Notifications?page=1",
            "/ResidentPolls?page=1",
            "/ResidentMaintenance?status=open"
        })
        {
            var response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK,
                path + " returned " + (int)response.StatusCode);
        }
    }
}
