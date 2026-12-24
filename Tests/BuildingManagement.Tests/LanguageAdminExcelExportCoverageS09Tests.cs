using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="LanguageAdministrationService.ExportExcelAsync"/>: the active
/// entry/culture matrix, stored-value preference, resource fallback and the
/// header-only workbook produced when there is nothing to export.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminExcelExportCoverageS09Tests
{
    [Fact]
    public async Task ExportExcelAsync_WritesEnabledCulturesOnlyAndFallsBackToResources()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(
                Language("en", isDefault: true, sortOrder: 1),
                Language("ar", sortOrder: 0),
                Language("de", enabled: false));
            db.TranslationEntries.AddRange(
                new TranslationEntryEntity
                {
                    Key = "Sidebar_IdentityGovernance", Category = "Shared", SourceGroup = "Views",
                    Description = "Governance", IsArchived = false, UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationEntryEntity
                {
                    Key = "Plain_Key", Category = "Views", SourceGroup = "Home",
                    IsArchived = false, UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationEntryEntity
                {
                    Key = "Archived_Key", Category = "Views", SourceGroup = "Home",
                    IsArchived = true, UpdatedAtUtc = DateTime.UtcNow
                });
            db.TranslationValues.AddRange(
                new TranslationValueEntity
                {
                    Key = "Plain_Key", CultureCode = "ar", Value = "قيمة", UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationValueEntity
                {
                    Key = "Sidebar_IdentityGovernance", CultureCode = "en",
                    Value = "ط§ظ„ط­ظƒظˆظ…ط©", UpdatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        var bytes = await CreateService(factory).ExportExcelAsync(CancellationToken.None);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Translations");
        Assert.Equal("Key", sheet.Cell(1, 1).GetString());
        Assert.Equal("Value", sheet.Cell(1, 6).GetString());
        Assert.Equal(5, sheet.LastRowUsed()!.RowNumber());
        var rows = Enumerable.Range(2, 4).Select(row => (
            Key: sheet.Cell(row, 1).GetString(),
            Category: sheet.Cell(row, 2).GetString(),
            Culture: sheet.Cell(row, 5).GetString(),
            Value: sheet.Cell(row, 6).GetString())).ToList();
        Assert.DoesNotContain(rows, row => row.Culture == "de");
        Assert.DoesNotContain(rows, row => row.Key == "Archived_Key");
        Assert.Contains(rows, row => row.Key == "Plain_Key" && row.Culture == "ar" && row.Value == "قيمة");
        Assert.Contains(rows, row => row.Key == "Plain_Key" && row.Culture == "en" && row.Value == "");
        Assert.Contains(rows, row => row.Key == "Sidebar_IdentityGovernance" && row.Category == "Shared"
            && row.Culture == "en" && row.Value == "Identity & Access Governance");
    }

    [Fact]
    public async Task ExportExcelAsync_WithoutEntriesWritesOnlyTheHeader()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("en", isDefault: true));
            await db.SaveChangesAsync();
        }

        var bytes = await CreateService(factory).ExportExcelAsync(CancellationToken.None);

        using var workbook = new XLWorkbook(new MemoryStream(bytes));
        var sheet = workbook.Worksheet("Translations");
        Assert.Equal(1, sheet.LastRowUsed()!.RowNumber());
        Assert.Equal("Key", sheet.Cell(1, 1).GetString());
    }

    private static LanguageAdministrationService CreateService(LanguageAdminInMemoryFactoryCoverageS09 factory) =>
        new(factory, new Mock<IAuditLogger>().Object, NullLogger<LanguageAdministrationService>.Instance);

    private static LanguageEntity Language(string culture, bool enabled = true, bool isDefault = false, int sortOrder = 0) => new()
    {
        CultureCode = culture,
        EnglishName = culture,
        NativeName = culture,
        Direction = "LTR",
        IsEnabled = enabled,
        IsDefault = isDefault,
        SortOrder = sortOrder
    };
}
