using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the language catalog endpoints registered by MobileApiRegistration.Languages1:
/// listing, language and translation saves (success and service rejection), the Excel
/// template and CSV export.
/// </summary>
public sealed class MobileLanguagesCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    private static HttpClient SuperAdmin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);

    [Fact]
    public async Task Language_catalog_requires_authorization_and_the_global_settings_permission()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.GetAsync("/api/v1/mobile/platform/languages")).StatusCode);
        var resident = host.CreateClient(actors.ResidentId.ToString("D"), "resident",
            actors.BuildingId, actors.ApartmentId, actors.TenantId, MobileCoverageS06Actors.Stamp);
        var residentResponse = await resident.GetAsync(
            "/api/v1/mobile/platform/languages?missingOnly=false");
        var residentBody = await residentResponse.Content.ReadAsStringAsync();
        Assert.True(residentResponse.StatusCode == HttpStatusCode.Forbidden, residentBody);
    }

    [Fact]
    public async Task Language_catalog_lists_languages_and_filtered_translations()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        await using (var db = host.CreateDbContext())
        {
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "S06.Hello", Category = "Shared", SourceGroup = "Shared"
            });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "S06.Hello", CultureCode = "en", Value = "Hello"
            });
            await db.SaveChangesAsync();
        }

        var response = await SuperAdmin(host, actors).GetFromJsonAsync<JsonElement>(
            "/api/v1/mobile/platform/languages?culture=en&search=S06&missingOnly=false");

        Assert.Equal("en", response.GetProperty("culture").GetString());
        Assert.Equal(1, response.GetProperty("totalKeys").GetInt32());
        Assert.Equal(2, response.GetProperty("languages").GetArrayLength());
        var translation = Assert.Single(response.GetProperty("translations").EnumerateArray().ToArray());
        Assert.Equal("S06.Hello", translation.GetProperty("key").GetString());
        Assert.False(translation.GetProperty("isMissing").GetBoolean());
    }

    [Fact]
    public async Task Language_save_validates_input_and_persists_a_valid_language()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var invalid = await client.PostAsJsonAsync("/api/v1/mobile/platform/languages", new
        {
            culture = "", englishName = "X", nativeName = "X", direction = "LTR",
            sortOrder = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var unsupportedCulture = await client.PostAsJsonAsync("/api/v1/mobile/platform/languages", new
        {
            culture = "xx", englishName = "X", nativeName = "X", direction = "LTR",
            sortOrder = 1
        });
        Assert.Equal(HttpStatusCode.BadRequest, unsupportedCulture.StatusCode);

        var saved = await client.PostAsJsonAsync("/api/v1/mobile/platform/languages", new
        {
            culture = "fr", englishName = "French", nativeName = "Français", direction = "LTR",
            fallbackCulture = "ar", flag = "fr", enabled = true, isDefault = false, sortOrder = 3
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        await using var db = host.CreateDbContext();
        Assert.True(await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .AnyAsync(db.Languages, item => item.CultureCode == "fr" && item.IsEnabled));
    }

    [Fact]
    public async Task Translation_save_persists_a_value_and_rejects_invalid_payloads()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var invalid = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations", new
        {
            key = "", culture = "en", value = "Hello"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var disabledCulture = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations", new
        {
            key = "S06.Key", culture = "de", value = "Hallo"
        });
        Assert.Equal(HttpStatusCode.BadRequest, disabledCulture.StatusCode);

        var saved = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations", new
        {
            key = "S06.Key", category = "Shared", sourceGroup = "Shared",
            description = "coverage", culture = "en", value = "Stored value"
        });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);

        await using var db = host.CreateDbContext();
        var value = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .SingleAsync(db.TranslationValues, item => item.Key == "S06.Key" && item.CultureCode == "en");
        Assert.Equal("Stored value", value.Value);
    }

    [Fact]
    public async Task Template_and_csv_exports_return_files()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var template = await client.GetAsync("/api/v1/mobile/platform/translations/template.xlsx");
        Assert.Equal(HttpStatusCode.OK, template.StatusCode);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            template.Content.Headers.ContentType?.MediaType);
        Assert.NotEmpty(await template.Content.ReadAsByteArrayAsync());

        var csv = await client.GetAsync("/api/v1/mobile/platform/translations/export.csv");
        Assert.Equal(HttpStatusCode.OK, csv.StatusCode);
        var csvBytes = await csv.Content.ReadAsByteArrayAsync();
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, csvBytes.Take(3).ToArray());
        Assert.Contains("Key,Category,SourceGroup,Description,Culture,Value",
            System.Text.Encoding.UTF8.GetString(csvBytes));
    }
}
