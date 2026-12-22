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
        var client = await WebSignIn.SignInAsync(factory, "01000000088", E2EDatabaseSeeder.Pin, "admin:");
        await WebSignIn.AssertSignedInAsync(client, "/AdminHome");

        var results = new List<string>();
        foreach (var path in new[]
        {
            "/AdminHome", "/AdminApts", "/AdminResidents", "/Wallet", "/Expenses",
            "/Revenues", "/Categories", "/Polls", "/Maintenance", "/Notifications",
            "/Reports", "/Dvrs", "/Settings/Building", "/AuditLog", "/Help", "/PhoneCorrection"
        })
        {
            var response = await client.GetAsync(path);
            if (response.StatusCode != HttpStatusCode.OK)
                results.Add(path + " returned " + (int)response.StatusCode);
        }

        Assert.True(results.Count == 0, string.Join(Environment.NewLine, results));

        // These platform pages are restricted to SuperAdmin, which a building admin is not.
        foreach (var path in new[]
        {
            "/Permissions", "/ApplicationLogs", "/SystemHealth", "/IdentityGovernance",
            "/AccountManagement", "/Admins", "/ResidentAccountProvisioning", "/LanguageManagement"
        })
        {
            var response = await client.GetAsync(path);
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        }
    }
}
