using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Text.RegularExpressions;

namespace BuildingManagement.Tests;

/// <summary>Web-page integration tests that sign in as the seeded resident.</summary>
public class ResidentWebIntegrationTests
{
    private static string ExtractToken(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    private static string ExtractHidden(string html, string name) =>
        Regex.Match(html, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<HttpClient> SignInAsync(IntegrationAppFactory factory)
    {
        var client = factory.CreateClient();
        var loginPage = await client.GetStringAsync("/Account/UnifiedLogin");

        var response = await client.PostAsync("/Account/UnifiedLogin", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Identifier"] = "01000000099",
                ["Credential"] = E2EDatabaseSeeder.Pin,
                ["__RequestVerificationToken"] = ExtractToken(loginPage)
            }));

        // A multi-context account first chooses its workspace.
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("SelectRoleContext") == true)
        {
            var page = await response.Content.ReadAsStringAsync();
            await client.PostAsync("/Account/SelectRoleContext", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["sessionToken"] = ExtractHidden(page, "sessionToken"),
                    ["contextId"] = ExtractHidden(page, "contextId"),
                    ["__RequestVerificationToken"] = ExtractToken(page)
                }));
        }

        return client;
    }

    [SqlServerFact]
    public async Task Resident_pages_render_after_sign_in()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await SignInAsync(factory);

        foreach (var path in new[]
        {
            "/ResidentHome", "/ResidentWallet", "/Settings/Own",
            "/Notifications", "/ResidentPolls", "/ResidentMaintenance"
        })
        {
            var response = await client.GetAsync(path);
            Assert.True(response.StatusCode == HttpStatusCode.OK,
                path + " returned " + (int)response.StatusCode);
        }
    }
}
