using BuildingManagementMvc;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the validation, sanitization, normalization and persistence branches of
/// <see cref="LanguageAdministrationService.SaveTranslationAsync"/> and
/// <see cref="LanguageAdministrationService.ImportTranslationsAsync"/>.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminTranslationMutationsCoverageS09Tests
{
    [Theory]
    [InlineData("", "Views", "Group", "Value")]
    [InlineData("Valid_Key", "Views", "Group", "")]
    [InlineData("Same_Key", "Views", "Group", "Same_Key")]
    [InlineData("Script_Key", "Views", "Group", "<script>alert(1)</script>")]
    public async Task SaveTranslationAsync_RejectsInvalidKeysAndValues(string key, string category, string group, string value)
    {
        var (service, _, _) = CreateService();

        var result = await service.SaveTranslationAsync(key, category, group, null, "en", value,
            "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_TranslationInvalid"), result.Message);
    }

    [Fact]
    public async Task SaveTranslationAsync_RejectsOverlongKeyAndValue()
    {
        var (service, _, _) = CreateService();

        var longKey = await service.SaveTranslationAsync(new string('K', 201), "Views", "Group", null, "en",
            "Value", "tester", CancellationToken.None);
        var longValue = await service.SaveTranslationAsync("Valid_Key", "Views", "Group", null, "en",
            new string('V', 4001), "tester", CancellationToken.None);

        Assert.False(longKey.Success);
        Assert.False(longValue.Success);
    }

    [Fact]
    public async Task SaveTranslationAsync_RejectsUnknownOrDisabledCulture()
    {
        var (service, _, factory) = CreateService();
        await SeedLanguagesAsync(factory);

        var disabled = await service.SaveTranslationAsync("Valid_Key", "Views", "Group", null, "fr",
            "Valeur", "tester", CancellationToken.None);
        var unknown = await service.SaveTranslationAsync("Valid_Key", "Views", "Group", null, "de",
            "Wert", "tester", CancellationToken.None);

        Assert.False(disabled.Success);
        Assert.Equal(Loc.T("LanguageAdmin_LanguageNotEnabled"), disabled.Message);
        Assert.False(unknown.Success);
        Assert.Equal(Loc.T("LanguageAdmin_LanguageNotEnabled"), unknown.Message);
    }

    [Fact]
    public async Task SaveTranslationAsync_CreatesEntryAndValueWithNormalizedMetadata()
    {
        var (service, audit, factory) = CreateService();
        await SeedLanguagesAsync(factory);

        var result = await service.SaveTranslationAsync("New_Key", "NotACategory",
            new string('S', 200), new string('D', 600), "en",
            "<b onclick=\"x\">Safe</b><script>bad()</script> tail", "tester", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_TranslationSaved"), result.Message);
        await using var db = factory.CreateDbContext();
        var entry = await db.TranslationEntries.SingleAsync(row => row.Key == "New_Key");
        Assert.Equal("System", entry.Category);
        Assert.Equal(160, entry.SourceGroup.Length);
        Assert.Equal(500, entry.Description!.Length);
        Assert.False(entry.IsArchived);
        Assert.Equal("tester", entry.UpdatedBy);
        var value = await db.TranslationValues.SingleAsync(row => row.Key == "New_Key");
        Assert.Equal("en", value.CultureCode);
        Assert.Equal("<b>Safe</b> tail", value.Value);
        audit.Verify(log => log.LogAsync("Language.Translation.Updated", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task SaveTranslationAsync_UpdatesAndUnarchivesExistingRows()
    {
        var (service, _, factory) = CreateService();
        await SeedLanguagesAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Existing_Key", Category = "Views", SourceGroup = "Old", Description = "Old",
                IsArchived = true, UpdatedAtUtc = DateTime.UtcNow
            });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "Existing_Key", CultureCode = "ar", Value = "Old value", UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var result = await service.SaveTranslationAsync("Existing_Key", "Shared", " NewGroup ",
            " New description ", "ar", "New value", "tester", CancellationToken.None);

        Assert.True(result.Success);
        await using var verify = factory.CreateDbContext();
        var entry = await verify.TranslationEntries.SingleAsync(row => row.Key == "Existing_Key");
        Assert.False(entry.IsArchived);
        Assert.Equal("Shared", entry.Category);
        Assert.Equal("NewGroup", entry.SourceGroup);
        Assert.Equal("New description", entry.Description);
        Assert.Equal("New value",
            (await verify.TranslationValues.SingleAsync(row => row.Key == "Existing_Key")).Value);
    }

    [Fact]
    public async Task ImportTranslationsAsync_ReturnsZeroWhenNoRowIsValid()
    {
        var (service, audit, _) = CreateService();
        var rows = new[]
        {
            new TranslationImportRow("", "Views", "Group", "", "ar", "Value"),
            new TranslationImportRow("Key_Only", "Views", "Group", "", "ar", "Key_Only"),
            new TranslationImportRow("Script_Only", "Views", "Group", "", "ar", "<script>x</script>")
        };

        var imported = await service.ImportTranslationsAsync(rows, "tester", CancellationToken.None);

        Assert.Equal(0, imported);
        audit.Verify(log => log.LogAsync("Language.Translation.Imported", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Never);
    }

    [Fact]
    public async Task ImportTranslationsAsync_ReturnsZeroWhenNoCultureIsEnabled()
    {
        var (service, _, factory) = CreateService();
        await using (var db = factory.CreateDbContext())
        {
            db.Languages.Add(Language("ar", enabled: false));
            await db.SaveChangesAsync();
        }
        var rows = new[]
        {
            new TranslationImportRow("Valid_Key", "Views", "Group", "", "ar", "Value")
        };

        Assert.Equal(0, await service.ImportTranslationsAsync(rows, "tester", CancellationToken.None));
    }

    [Fact]
    public async Task ImportTranslationsAsync_CreatesUpdatesAndCanonicalizesRows()
    {
        var (service, audit, factory) = CreateService();
        await SeedLanguagesAsync(factory);
        await using (var db = factory.CreateDbContext())
        {
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Existing_Key", Category = "Views", SourceGroup = "Old", Description = "Old",
                IsArchived = true, UpdatedAtUtc = DateTime.UtcNow
            });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "Existing_Key", CultureCode = "ar", Value = "Old value", UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var rows = new[]
        {
            new TranslationImportRow(" New_Key ", "Views", " ", " ", "EN", "<b>Hello</b>"),
            new TranslationImportRow("Existing_Key", "Shared", "Group", "", "en", "English value"),
            new TranslationImportRow("Existing_Key", "NotACategory", " NewGroup ", " New description ", "ar", "New value"),
            new TranslationImportRow("Disabled_Culture", "Shared", "Group", "", "fr", "Valeur"),
            new TranslationImportRow("Long_Key", "Shared", new string('G', 200), new string('D', 600), "ar", "Long metadata")
        };

        var imported = await service.ImportTranslationsAsync(rows, "tester", CancellationToken.None);

        Assert.Equal(4, imported);
        await using var verify = factory.CreateDbContext();
        var created = await verify.TranslationEntries.SingleAsync(entry => entry.Key == "New_Key");
        Assert.Equal("Views", created.Category);
        Assert.Equal("Shared", created.SourceGroup);
        Assert.Null(created.Description);
        Assert.Equal("tester", created.UpdatedBy);
        var createdValue = await verify.TranslationValues.SingleAsync(value => value.Key == "New_Key");
        Assert.Equal("en", createdValue.CultureCode);
        Assert.Equal("<b>Hello</b>", createdValue.Value);
        var updated = await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Existing_Key");
        Assert.False(updated.IsArchived);
        Assert.Equal("System", updated.Category);
        Assert.Equal("NewGroup", updated.SourceGroup);
        Assert.Equal("New description", updated.Description);
        Assert.Equal("New value", (await verify.TranslationValues.SingleAsync(
            value => value.Key == "Existing_Key" && value.CultureCode == "ar")).Value);
        Assert.Equal("English value", (await verify.TranslationValues.SingleAsync(
            value => value.Key == "Existing_Key" && value.CultureCode == "en")).Value);
        var longEntry = await verify.TranslationEntries.SingleAsync(entry => entry.Key == "Long_Key");
        Assert.Equal(160, longEntry.SourceGroup.Length);
        Assert.Equal(500, longEntry.Description!.Length);
        Assert.False(await verify.TranslationEntries.AnyAsync(entry => entry.Key == "Disabled_Culture"));
        audit.Verify(log => log.LogAsync("Language.Translation.Imported", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Once);
    }

    private static (LanguageAdministrationService Service, Mock<IAuditLogger> Audit, LanguageAdminInMemoryFactoryCoverageS09 Factory) CreateService()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        var audit = new Mock<IAuditLogger>();
        var service = new LanguageAdministrationService(factory, audit.Object,
            NullLogger<LanguageAdministrationService>.Instance);
        return (service, audit, factory);
    }

    private static async Task SeedLanguagesAsync(LanguageAdminInMemoryFactoryCoverageS09 factory)
    {
        await using var db = factory.CreateDbContext();
        db.Languages.AddRange(Language("ar", isDefault: true), Language("en"), Language("fr", enabled: false));
        await db.SaveChangesAsync();
    }

    private static LanguageEntity Language(string culture, bool enabled = true, bool isDefault = false) => new()
    {
        CultureCode = culture,
        EnglishName = culture,
        NativeName = culture,
        Direction = "LTR",
        IsEnabled = enabled,
        IsDefault = isDefault
    };
}
