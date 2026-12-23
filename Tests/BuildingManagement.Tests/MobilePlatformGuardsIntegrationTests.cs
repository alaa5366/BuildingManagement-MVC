using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Guards on the platform surface of the mobile API, exercised with a real
/// MFA-authenticated SuperAdmin: invalid payloads are rejected and unknown ids never
/// succeed, while no shared data is mutated.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobilePlatformGuardsIntegrationTests
{
    private static HttpClient CreateClient(IntegrationAppFactory factory, string accessToken)
    {
        var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return client;
    }

    [SqlServerFact]
    public async Task Invalid_language_and_translation_payloads_are_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        var language = await client.PostAsJsonAsync("/api/v1/mobile/platform/languages", new
        {
            culture = "", englishName = "English", nativeName = "English", direction = "LTR",
            enabled = true, isDefault = false, sortOrder = 0
        });
        var translation = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations", new
        {
            key = "", culture = "ar", value = "text"
        });

        Assert.Equal(HttpStatusCode.BadRequest, language.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, translation.StatusCode);
    }

    [SqlServerFact]
    public async Task Translation_template_downloads_as_an_xlsx()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        var response = await client.GetAsync("/api/v1/mobile/platform/translations/template.xlsx");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            response.Content.Headers.ContentType?.MediaType);
    }

    [SqlServerFact]
    public async Task Unknown_account_and_admin_ids_never_succeed()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));
        var unknown = Guid.NewGuid();

        var resetPin = await client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/accounts/{unknown:D}/reset-pin", new { identityVerified = true });
        var accountStatus = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/superadmin/accounts/{unknown:D}/status", new { activate = true, identityVerified = true });
        var updateAdmin = await client.PutAsJsonAsync($"/api/v1/mobile/superadmin/admins/{unknown:D}", new
        {
            name = "Admin", phone = "01000000001", permissions = Array.Empty<string>(), isActive = true
        });
        var adminStatus = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/superadmin/admins/{unknown:D}/status", new { activate = true });
        var deleteAdmin = await client.DeleteAsync($"/api/v1/mobile/superadmin/admins/{unknown:D}");

        // The reset-pin endpoint reports failure in its body instead of throwing.
        Assert.Equal(HttpStatusCode.OK, resetPin.StatusCode);
        Assert.Contains("\"success\":false", await resetPin.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.OK, accountStatus.StatusCode);
        Assert.Contains("\"success\":false", await accountStatus.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.NotFound, updateAdmin.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, adminStatus.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, deleteAdmin.StatusCode);
    }

    [SqlServerFact]
    public async Task Invalid_global_settings_payload_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        var response = await client.PutAsJsonAsync("/api/v1/mobile/settings/global", new
        {
            appName = "",
            defaultLanguage = "ar",
            enablePolls = true, enableMaintenance = true, enableOcr = true,
            enableQrAccess = true, enableWhatsApp = true,
            sessionTimeoutDays = 7, maxPinAttempts = 5
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Language_page_accepts_filters()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        var response = await client.GetAsync(
            "/api/v1/mobile/platform/languages?category=Shared&search=Login&missingOnly=true");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Platform_reads_accept_filters_and_unknown_resources_are_guarded()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        // Filters are normalized and paging is clamped instead of failing.
        var accounts = await client.GetAsync(
            "/api/v1/mobile/superadmin/accounts?page=0&pageSize=500&search=x&role=resident&status=active");
        Assert.Equal(HttpStatusCode.OK, accounts.StatusCode);

        var permissions = await client.GetAsync($"/api/v1/mobile/platform/permissions/{Guid.NewGuid():D}");
        Assert.True(permissions.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
            "permissions " + (int)permissions.StatusCode);

        var buildingSettingsRead = await client.GetAsync(
            $"/api/v1/mobile/settings/building?buildingId={E2EDatabaseSeeder.BuildingId}");
        Assert.Equal(HttpStatusCode.OK, buildingSettingsRead.StatusCode);

        // A superadmin must name the building explicitly when writing settings.
        var buildingSettingsWrite = await client.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = "Tower", address = "Address", whatsappNumber = "01000000000",
            invoiceDayOfMonth = 1, expenseDistribution = "equal", votingQuorumPercent = 50, currency = "EGP"
        });
        Assert.Equal(HttpStatusCode.BadRequest, buildingSettingsWrite.StatusCode);
    }

    [SqlServerFact]
    public async Task Unknown_backup_file_is_not_downloaded_or_deleted()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = CreateClient(factory, await MobileSignIn.SuperAdminAccessTokenAsync(factory));

        var download = await client.GetAsync("/api/v1/mobile/platform/backups/does-not-exist.zip/download");
        var delete = await client.DeleteAsync("/api/v1/mobile/platform/backups/does-not-exist.zip");

        Assert.True(download.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest,
            "download " + (int)download.StatusCode);
        Assert.True(delete.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.BadRequest
                or HttpStatusCode.OK or HttpStatusCode.NoContent,
            "delete " + (int)delete.StatusCode);
        // Whatever the endpoint reports, the file must not exist afterwards.
        var downloadAgain = await client.GetAsync("/api/v1/mobile/platform/backups/does-not-exist.zip/download");
        Assert.Equal(download.StatusCode, downloadAgain.StatusCode);
    }
}
