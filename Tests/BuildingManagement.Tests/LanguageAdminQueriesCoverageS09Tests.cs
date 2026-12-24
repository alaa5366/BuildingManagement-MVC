using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the culture-selection fallbacks, category/search/missing filters,
/// grouping and per-language counting of
/// <see cref="LanguageAdministrationService.GetPageAsync"/>.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminQueriesCoverageS09Tests
{
    [Fact]
    public async Task GetPageAsync_SelectsFirstEnabledLanguageWhenNothingIsDefault()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(
                Language("de", enabled: false, sortOrder: 0),
                Language("fr", sortOrder: 5));
            await db.SaveChangesAsync();
        }

        var page = await CreateService(factory).GetPageAsync(null, null, null, false, CancellationToken.None);

        Assert.Equal("fr", page.Culture);
    }

    [Fact]
    public async Task GetPageAsync_FallsBackToArabicWhenNoLanguageIsEnabled()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("en", enabled: false, isDefault: true));
            await db.SaveChangesAsync();
        }

        var page = await CreateService(factory).GetPageAsync("en", null, null, false, CancellationToken.None);

        Assert.Equal("ar", page.Culture);
    }

    [Fact]
    public async Task GetPageAsync_PrefersTheDefaultWhenTheRequestedCultureIsDisabled()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(
                Language("ar", isDefault: true),
                Language("fr", enabled: false));
            await db.SaveChangesAsync();
        }

        var page = await CreateService(factory).GetPageAsync("fr", null, null, false, CancellationToken.None);

        Assert.Equal("ar", page.Culture);
    }

    [Fact]
    public async Task GetPageAsync_FiltersByCategorySearchAndMissingState()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("ar", isDefault: true));
            db.TranslationEntries.AddRange(
                Entry("Invoice_Total", "Controllers", "Home", null),
                Entry("Other_Key", "Views", "Invoice/Index", null),
                Entry("Group_Key", "Views", "Home", "invoice note"),
                Entry("Translated_Key", "Views", "Home", null),
                new TranslationEntryEntity
                {
                    Key = "Archived_Key", Category = "Views", SourceGroup = "Home",
                    IsArchived = true, UpdatedAtUtc = DateTime.UtcNow
                });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "Translated_Key", CultureCode = "ar", Value = "قيمة صحيحة", UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(factory);
        var byCategory = await service.GetPageAsync("ar", "Views", null, false, CancellationToken.None);
        var byKey = await service.GetPageAsync("ar", null, "Invoice_Total", false, CancellationToken.None);
        var byGroup = await service.GetPageAsync("ar", null, "Invoice/Index", false, CancellationToken.None);
        var byDescription = await service.GetPageAsync("ar", null, "invoice note", false, CancellationToken.None);
        var missingOnly = await service.GetPageAsync("ar", null, null, true, CancellationToken.None);

        Assert.Equal(new[] { "Group_Key", "Other_Key", "Translated_Key" },
            byCategory.Entries.Select(entry => entry.Key).OrderBy(key => key));
        Assert.Equal("Invoice_Total", Assert.Single(byKey.Entries).Key);
        Assert.Equal("Other_Key", Assert.Single(byGroup.Entries).Key);
        Assert.Equal("Group_Key", Assert.Single(byDescription.Entries).Key);
        Assert.DoesNotContain(missingOnly.Entries, entry => entry.Key == "Translated_Key");
        Assert.Contains(missingOnly.Entries, entry => entry.Key == "Other_Key");
        Assert.Equal(3, missingOnly.MissingCount);
        Assert.True(missingOnly.MissingOnly);
        Assert.Equal(3, byCategory.TotalKeys);
        Assert.DoesNotContain(byCategory.Entries, entry => entry.Key == "Archived_Key");
    }

    [Fact]
    public async Task GetPageAsync_GroupsRowsAndCountsTranslationsPerEnabledLanguage()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.AddRange(
                Language("ar", isDefault: true),
                Language("en"),
                Language("fr"),
                Language("de", enabled: false));
            db.TranslationEntries.AddRange(
                Entry("Alpha_Key", "Views", "Home", null),
                Entry("Beta_Key", "Views", "Home", null),
                Entry("Gamma_Key", "Shared", "Layout", null));
            db.TranslationValues.AddRange(
                new TranslationValueEntity
                {
                    Key = "Alpha_Key", CultureCode = "ar", Value = "قيمة", UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationValueEntity
                {
                    Key = "Alpha_Key", CultureCode = "en", Value = "Value", UpdatedAtUtc = DateTime.UtcNow
                },
                new TranslationValueEntity
                {
                    Key = "Alpha_Key", CultureCode = "de", Value = "Wert", UpdatedAtUtc = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        }

        var page = await CreateService(factory).GetPageAsync("ar", null, null, false, CancellationToken.None);
        var alpha = Assert.Single(page.Entries, entry => entry.Key == "Alpha_Key");
        var beta = Assert.Single(page.Entries, entry => entry.Key == "Beta_Key");

        Assert.Equal(2, alpha.LanguageCount);
        Assert.False(alpha.IsMissing);
        Assert.Equal(0, beta.LanguageCount);
        Assert.True(beta.IsMissing);
        var home = Assert.Single(page.Groups, group => group is { Category: "Views", SourceGroup: "Home" });
        Assert.Equal(2, home.Total);
        Assert.Equal(1, home.Missing);
        Assert.Contains(page.Groups, group => group is { Category: "Shared", SourceGroup: "Layout", Total: 1, Missing: 1 });
        Assert.Equal(2, page.MissingCount);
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

    private static TranslationEntryEntity Entry(string key, string category, string sourceGroup, string? description) => new()
    {
        Key = key,
        Category = category,
        SourceGroup = sourceGroup,
        Description = description,
        IsArchived = false,
        UpdatedAtUtc = DateTime.UtcNow
    };
}
