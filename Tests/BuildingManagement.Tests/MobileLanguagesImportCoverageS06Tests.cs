using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the Excel/CSV/JSON import and source-scan endpoints registered by
/// MobileApiRegistration.Languages1: workbook preview and confirmation (hash checks
/// included), JSON import validation and the localization key scanner.
/// </summary>
public sealed class MobileLanguagesImportCoverageS06Tests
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

    private static byte[] CreateWorkbook(params (string Key, string Culture, string Value)[] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Translations");
        var headers = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];
        for (var row = 0; row < rows.Length; row++)
        {
            sheet.Cell(row + 2, 1).Value = rows[row].Key;
            sheet.Cell(row + 2, 2).Value = "Shared";
            sheet.Cell(row + 2, 3).Value = "Shared";
            sheet.Cell(row + 2, 4).Value = "coverage workbook";
            sheet.Cell(row + 2, 5).Value = rows[row].Culture;
            sheet.Cell(row + 2, 6).Value = rows[row].Value;
        }
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static MultipartFormDataContent ExcelForm(byte[] bytes, string? expectedSha256 = null)
    {
        var content = new MultipartFormDataContent();
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        content.Add(file, "file", "translations.xlsx");
        if (expectedSha256 is not null)
            content.Add(new StringContent(expectedSha256), "expectedSha256");
        return content;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    [Fact]
    public async Task Excel_preview_rejects_an_empty_file_and_accepts_a_workbook()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var empty = await client.PostAsync("/api/v1/mobile/platform/translations/import/preview.xlsx",
            ExcelForm([]));
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        var bytes = CreateWorkbook(("S06.Workbook.Key", "en", "Workbook value"));
        var preview = await client.PostAsync("/api/v1/mobile/platform/translations/import/preview.xlsx",
            ExcelForm(bytes));
        var body = await preview.Content.ReadAsStringAsync();
        Assert.True(preview.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(1, document.RootElement.GetProperty("totalRows").GetInt32());
        Assert.Equal(1, document.RootElement.GetProperty("createCount").GetInt32());
        Assert.Equal(Hash(bytes), document.RootElement.GetProperty("sha256").GetString());

        var invalidWorkbook = await client.PostAsync("/api/v1/mobile/platform/translations/import/preview.xlsx",
            ExcelForm(CreateWorkbook(("S06.Workbook.Key", "zz", "Value"))));
        Assert.Equal(HttpStatusCode.OK, invalidWorkbook.StatusCode);
        using var invalidDocument = JsonDocument.Parse(await invalidWorkbook.Content.ReadAsStringAsync());
        Assert.Equal(1, invalidDocument.RootElement.GetProperty("invalidCount").GetInt32());
    }

    [Fact]
    public async Task Excel_confirmation_checks_the_hash_and_imports_valid_rows()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var bytes = CreateWorkbook(("S06.Confirmed.Key", "en", "Confirmed value"));

        var missingHash = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/confirm.xlsx", ExcelForm(bytes, "short"));
        var missingHashBody = await missingHash.Content.ReadAsStringAsync();
        Assert.True(missingHash.StatusCode == HttpStatusCode.BadRequest, missingHashBody);

        var staleHash = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/confirm.xlsx", ExcelForm(bytes, new string('A', 64)));
        Assert.Equal(HttpStatusCode.Conflict, staleHash.StatusCode);

        var invalidWorkbook = CreateWorkbook(("S06.Confirmed.Key", "zz", "Value"));
        var invalidRows = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/confirm.xlsx",
            ExcelForm(invalidWorkbook, Hash(invalidWorkbook)));
        var invalidRowsBody = await invalidRows.Content.ReadAsStringAsync();
        Assert.True(invalidRows.StatusCode == HttpStatusCode.BadRequest, invalidRowsBody);

        var confirmed = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/confirm.xlsx", ExcelForm(bytes, Hash(bytes)));
        var body = await confirmed.Content.ReadAsStringAsync();
        Assert.True(confirmed.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(1, document.RootElement.GetProperty("imported").GetInt32());
    }

    [Fact]
    public async Task Json_import_validates_the_row_batch_and_imports_rows()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);

        var empty = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations/import",
            new { rows = Array.Empty<object>() });
        Assert.Equal(HttpStatusCode.BadRequest, empty.StatusCode);

        var oversized = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations/import",
            new { rows = new[] { new { key = new string('k', 201), culture = "en", value = "v" } } });
        Assert.Equal(HttpStatusCode.BadRequest, oversized.StatusCode);

        var imported = await client.PostAsJsonAsync("/api/v1/mobile/platform/translations/import", new
        {
            rows = new[]
            {
                new { key = "S06.Json.Key", category = "Shared", sourceGroup = "Shared",
                    description = "json import", culture = "en", value = "Json value" }
            }
        });
        var body = await imported.Content.ReadAsStringAsync();
        Assert.True(imported.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.Equal(1, document.RootElement.GetProperty("imported").GetInt32());
    }

    [Fact]
    public async Task Malformed_workbooks_are_rejected_with_a_bad_request()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var client = SuperAdmin(host, actors);
        var garbage = new byte[] { 1, 2, 3, 4 };

        var preview = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/preview.xlsx", ExcelForm(garbage));
        Assert.Equal(HttpStatusCode.BadRequest, preview.StatusCode);

        var confirm = await client.PostAsync(
            "/api/v1/mobile/platform/translations/import/confirm.xlsx", ExcelForm(garbage, Hash(garbage)));
        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);
    }

    [Fact]
    public async Task Scan_discovers_literal_keys_in_the_content_root()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var root = host.Services.GetRequiredService<IWebHostEnvironment>().ContentRootPath;
        var servicesFolder = Path.Combine(root, "Services");
        Directory.CreateDirectory(servicesFolder);
        await File.WriteAllTextAsync(Path.Combine(servicesFolder, "S06Scanned.cs"),
            "public static class S06Scanned { public static string Value => Loc.T(\"S06.Scan.Key\"); }");

        var response = await SuperAdmin(host, actors)
            .PostAsync("/api/v1/mobile/platform/translations/scan", null);

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.True(document.RootElement.GetProperty("discovered").GetInt32() >= 1);
    }
}
