using System.Text.RegularExpressions;

namespace BuildingManagement.Tests;

/// <summary>Signs a user in through the real web login form inside the test server.</summary>
internal static class WebSignIn
{
    internal static string ExtractToken(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;

    internal static string ExtractHidden(string html, string name) =>
        Regex.Match(html, $"name=\"{name}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    /// <summary>
    /// Signs in through the login form. When the account has several contexts,
    /// <paramref name="contextPrefix"/> (for example <c>admin:</c> or <c>resident:</c>)
    /// selects the matching workspace instead of the first one.
    /// </summary>
    internal static async Task<HttpClient> SignInAsync(
        IntegrationAppFactory factory, string phone, string pin, string? contextPrefix = null)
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

        var responseHtml = await response.Content.ReadAsStringAsync();
        if (responseHtml.Contains("name=\"Identifier\"", StringComparison.Ordinal))
        {
            var messages = string.Join(" | ", Regex.Matches(
                    responseHtml,
                    "<div[^>]*class=\"[^\"]*(?:alert|text-danger|validation-summary)[^\"]*\"[^>]*>(.*?)</div>",
                    RegexOptions.Singleline)
                .Select(match => Regex.Replace(match.Groups[1].Value, "<[^>]+>", " "))
                .Select(text => Regex.Replace(text, "\\s+", " ").Trim())
                .Where(text => text.Length > 0));
            throw new InvalidOperationException(
                $"Sign-in did not complete for {phone}. Page messages: {messages}. " +
                $"Diagnostics: {await IntegrationDiagnostics.DescribeAsync(factory)}");
        }

        // A multi-context account first chooses its workspace.
        if (response.RequestMessage?.RequestUri?.AbsolutePath.Contains("SelectRoleContext") == true)
        {
            var page = await response.Content.ReadAsStringAsync();
            var form = page;
            if (contextPrefix != null)
            {
                form = Regex.Matches(page, "<form[^>]*>.*?</form>", RegexOptions.Singleline)
                    .Select(match => match.Value)
                    .FirstOrDefault(candidate => Regex.IsMatch(
                        candidate, "name=\"contextId\"[^>]*value=\"" + Regex.Escape(contextPrefix)))
                    ?? page;
            }

            await client.PostAsync("/Account/SelectRoleContext", new FormUrlEncodedContent(
                new Dictionary<string, string>
                {
                    ["sessionToken"] = ExtractHidden(form, "sessionToken"),
                    ["contextId"] = ExtractHidden(form, "contextId"),
                    ["__RequestVerificationToken"] = ExtractToken(form)
                }));
        }

        return client;
    }

    /// <summary>Asserts that the client is signed in and not being shown the login form.</summary>
    internal static async Task AssertSignedInAsync(HttpClient client, string path)
    {
        var html = await client.GetStringAsync(path);
        Assert.DoesNotContain("name=\"Identifier\"", html);
    }
}
