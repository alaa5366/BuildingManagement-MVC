using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the defensive parsing rules of
/// <see cref="LanguageAdministrationService.ParseTranslationExcel"/> and the
/// validation branches of <see cref="LanguageAdministrationService.PreviewExcelImportAsync"/>.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminExcelParseCoverageS09Tests
{
    [Fact]
    public void ParseTranslationExcel_RejectsNullEmptyAndOversizedPayloads()
    {
        Assert.Throws<InvalidDataException>(() => LanguageAdministrationService.ParseTranslationExcel(null!));
        Assert.Throws<InvalidDataException>(() => LanguageAdministrationService.ParseTranslationExcel([]));
        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(new byte[5 * 1024 * 1024 + 1]));
    }

    [Fact]
    public void ParseTranslationExcel_RejectsAWorkbookWithoutTheTranslationsSheet()
    {
        var bytes = BuildWorkbook(translationsSheet: false);

        var error = Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(bytes));

        Assert.Contains("Translations sheet", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseTranslationExcel_RejectsMismatchedAndFormulaHeaders()
    {
        var mismatched = BuildWorkbook(headers: ["Key", "Category", "SourceGroup", "Description", "Culture", "Wrong"]);
        var formula = BuildWorkbook(fill: sheet => sheet.Cell(1, 1).FormulaA1 = "\"Key\"");

        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(mismatched));
        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(formula));
    }

    [Fact]
    public void ParseTranslationExcel_RejectsFormulaCellsInDataRows()
    {
        var bytes = BuildWorkbook(fill: sheet =>
        {
            sheet.Cell(2, 1).Value = "Dashboard_Welcome";
            sheet.Cell(2, 5).Value = "ar";
            sheet.Cell(2, 6).FormulaA1 = "1+1";
        });

        var error = Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(bytes));

        Assert.Contains("row 2", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ParseTranslationExcel_RejectsWorkbooksWithoutDataRows()
    {
        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(BuildWorkbook()));
        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(BuildWorkbook(fill: sheet =>
            {
                sheet.Cell(2, 1).Value = "   ";
            })));
    }

    [Fact]
    public void ParseTranslationExcel_SkipsBlankRowsAndRejectsOverlongFields()
    {
        var withBlankRow = BuildWorkbook(fill: sheet =>
        {
            sheet.Cell(2, 1).Value = "  ";
            sheet.Cell(3, 1).Value = "Valid_Key";
            sheet.Cell(3, 2).Value = "Views";
            sheet.Cell(3, 5).Value = "ar";
            sheet.Cell(3, 6).Value = "قيمة";
        });
        var withOverlongKey = BuildWorkbook(fill: sheet =>
        {
            sheet.Cell(2, 1).Value = new string('K', 201);
            sheet.Cell(2, 5).Value = "ar";
            sheet.Cell(2, 6).Value = "Value";
        });

        Assert.Equal("Valid_Key", Assert.Single(LanguageAdministrationService.ParseTranslationExcel(withBlankRow)).Key);
        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(withOverlongKey));
    }

    [Fact]
    public async Task PreviewExcelImport_ClassifiesInvalidDuplicateSkippedAndChangedRows()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(Language("ar", isDefault: true), Language("en"), Language("fr", enabled: false));
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Existing_Key", Category = "Shared", SourceGroup = "Tests",
                IsArchived = false, UpdatedAtUtc = DateTime.UtcNow
            });
            db.TranslationValues.AddRange(
                new TranslationValueEntity
                {
                    Key = "Existing_Key", CultureCode = "ar", Value = "قيمة موجودة", UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationValueEntity
                {
                    Key = "Existing_Key", CultureCode = "en", Value = "Old value", UpdatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        var rows = new[]
        {
            new TranslationImportRow("Bad Key", "Shared", "Tests", "", "en", "Value"),
            new TranslationImportRow(new string('K', 201), "Shared", "Tests", "", "en", "Value"),
            new TranslationImportRow("Valid_Key", "Shared", "Tests", "", "fr", "Valeur"),
            new TranslationImportRow("Dup_Key", "Shared", "Tests", "", "en", "One"),
            new TranslationImportRow("Dup_Key", "Shared", "Tests", "", "en", "Two"),
            new TranslationImportRow("Long_Value_Key", "Shared", "Tests", "", "en", new string('V', 4001)),
            new TranslationImportRow("Corrupt_Value", "Shared", "Tests", "", "en", "Corrupt_Value"),
            new TranslationImportRow("Skip_Key", "Shared", "Tests", "", "en", ""),
            new TranslationImportRow("Create_Key", "Shared", "Tests", "", "en", "Created"),
            new TranslationImportRow("Existing_Key", "Shared", "Tests", "", "ar", "قيمة موجودة"),
            new TranslationImportRow("Existing_Key", "Shared", "Tests", "", "en", "New value")
        };

        var preview = await CreateService(factory)
            .PreviewExcelImportAsync(rows, new string('A', 64), CancellationToken.None);

        Assert.Equal(11, preview.TotalRows);
        Assert.Equal(6, preview.InvalidCount);
        Assert.Equal(1, preview.SkippedCount);
        Assert.Equal(2, preview.CreateCount);
        Assert.Equal(1, preview.UpdateCount);
        Assert.Equal(1, preview.UnchangedCount);
        Assert.Equal(11, preview.Items.Count);
        Assert.Contains(preview.Items, item => item.Error == "Invalid translation key.");
        Assert.Contains(preview.Items, item => item.Error == "Culture is not enabled.");
        Assert.Contains(preview.Items, item => item.Error == "Duplicate key and culture in workbook.");
        Assert.Contains(preview.Items, item => item.Error == "Translation value is invalid.");
        Assert.Contains(preview.Items, item => item is { Key: "Skip_Key", Action: "Skip", Error: null });
        Assert.Contains(preview.Items, item => item is { Key: "Create_Key", Action: "Create" });
        Assert.Contains(preview.Items, item => item is { Key: "Existing_Key", Culture: "en", Action: "Update" });
        Assert.Contains(preview.Items, item => item is { Key: "Existing_Key", Culture: "ar", Action: "Unchanged" });
        Assert.Equal(new string('A', 64), preview.Sha256);
    }

    [Fact]
    public async Task PreviewExcelImport_CapsTheItemListAt250()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("en", isDefault: true));
            await db.SaveChangesAsync();
        }
        var rows = Enumerable.Range(0, 260)
            .Select(index => new TranslationImportRow($"Key_{index}", "Shared", "Tests", "", "en", "Value"))
            .ToArray();

        var preview = await CreateService(factory)
            .PreviewExcelImportAsync(rows, "hash", CancellationToken.None);

        Assert.Equal(260, preview.TotalRows);
        Assert.Equal(260, preview.CreateCount);
        Assert.Equal(250, preview.Items.Count);
    }

    [Fact]
    public async Task PreviewExcelImport_WithNoRowsReturnsAnEmptyPreview()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();

        var preview = await CreateService(factory)
            .PreviewExcelImportAsync([], "hash", CancellationToken.None);

        Assert.Equal(0, preview.TotalRows);
        Assert.Empty(preview.Items);
    }

    private static LanguageAdministrationService CreateService(LanguageAdminInMemoryFactoryCoverageS09 factory) =>
        new(factory, new Mock<IAuditLogger>().Object, NullLogger<LanguageAdministrationService>.Instance);

    private static LanguageEntity Language(string culture, bool enabled = true, bool isDefault = false) => new()
    {
        CultureCode = culture,
        EnglishName = culture,
        NativeName = culture,
        Direction = "LTR",
        IsEnabled = enabled,
        IsDefault = isDefault
    };

    private static byte[] BuildWorkbook(
        Action<IXLWorksheet>? fill = null, bool translationsSheet = true, string[]? headers = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(translationsSheet ? "Translations" : "Other");
        var headerRow = headers ?? ["Key", "Category", "SourceGroup", "Description", "Culture", "Value"];
        for (var column = 1; column <= headerRow.Length; column++) sheet.Cell(1, column).Value = headerRow[column - 1];
        fill?.Invoke(sheet);
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }
}
