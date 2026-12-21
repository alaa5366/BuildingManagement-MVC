using System.Text.RegularExpressions;

namespace BuildingManagement.Tests;

/// <summary>Signs a user in through the real web login form inside the test server.</summary>
internal static class WebSignIn
{
    internal static string ExtractToken(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    internal static string ExtractHidden(string html, string name) =>
        Regex.Match(html, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    internal static async Task<HttpClient> SignInAsync(
        IntegrationAppFactory factory, string phone, string pin)
    {
        var client = factory.CreateClient();
        var loginPage = await client.GetStringAsync("/Account/UnifiedLogin");

        var response = await client.PostAsync("/Account/UnifiedLogin", new FormUrlEncodedContent(
            new Dictionary<string, string>
            {
                ["Identifier"] = phone,
                ["Credential"] = pin,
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
}
