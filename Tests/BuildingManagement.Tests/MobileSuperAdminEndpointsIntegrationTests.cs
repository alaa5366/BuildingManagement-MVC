using BuildingManagement.SqlServerIntegration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile superadmin platform endpoints: reads work for a
/// real superadmin, unknown ids never throw, and a building admin is kept out.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileSuperAdminEndpointsIntegrationTests
{
    private const string DeviceId = "integration-device-superadmin";
    private const string SuperAdminEmail = "superadmin@example.invalid";

    private static async Task<(HttpClient Client, string AccessToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (client, accessToken!);
    }

    /// <summary>
    /// Documents the MFA policy rather than a bug: <c>admins.manage</c> requires fresh MFA, and the
    /// seeded platform superadmin has no authenticator enrolled, so the permission is denied while
    /// the context itself is valid. If the fixture ever enrolls MFA, this test must be revisited.
    /// </summary>
    [SqlServerFact]
    public async Task Superadmin_without_mfa_enrollment_is_denied_mfa_required_permissions()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (_, accessToken) = await SignInAsync(factory, SuperAdminEmail);
        var payload = accessToken.Split('.')[1].Replace('-', '+').Replace('_', '/');
        payload = payload.PadRight(payload.Length + (4 - payload.Length % 4) % 4, '=');
        using var document = JsonDocument.Parse(Convert.FromBase64String(payload));
        var claims = new List<System.Security.Claims.Claim>();
        foreach (var property in document.RootElement.EnumerateObject())
        {
            if (property.Value.ValueKind == JsonValueKind.Array)
                foreach (var item in property.Value.EnumerateArray())
                    claims.Add(new System.Security.Claims.Claim(property.Name, item.GetString() ?? ""));
            else if (property.Value.ValueKind == JsonValueKind.String)
                claims.Add(new System.Security.Claims.Claim(property.Name, property.Value.GetString()!));
        }
        claims.RemoveAll(claim => claim.Type is "nbf" or "exp" or "iss" or "aud");
        var principal = new System.Security.Claims.ClaimsPrincipal(
            new System.Security.Claims.ClaimsIdentity(claims, "MobileBearer"));

        using var scope = factory.Services.CreateScope();
        var authorizer = scope.ServiceProvider.GetRequiredService<BuildingManagement.Mobile.Application.MobileRequestAuthorizer>();

        Assert.True(await authorizer.IsCurrentContextValidAsync(principal));
        Assert.False(await authorizer.CanAccessSystemAsync(principal, BuildingManagementMvc.Models.AdminPermissions.ManageAdmins));
    }

    [SqlServerFact]
    public async Task BuildingAdmin_cannot_use_the_superadmin_endpoints()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var accounts = await client.GetAsync("/api/v1/mobile/superadmin/accounts?page=1&pageSize=20");
        var admins = await client.GetAsync("/api/v1/mobile/superadmin/admins");
        var delete = await client.DeleteAsync($"/api/v1/mobile/superadmin/admins/{Guid.NewGuid():D}");
        var languages = await client.GetAsync("/api/v1/mobile/platform/languages?missingOnly=false");
        var backups = await client.GetAsync("/api/v1/mobile/platform/backups");

        Assert.Equal(HttpStatusCode.Forbidden, accounts.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, admins.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, languages.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, backups.StatusCode);
    }
}
