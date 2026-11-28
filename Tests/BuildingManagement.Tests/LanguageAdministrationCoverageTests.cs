using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class LanguageAdministrationCoverageTests
{
    [Fact]
    public async Task GetPageAsync_CountsResourceBackedTranslationsAsAvailable()
    {
        var factory = new TestContextFactory();
        await using (var db = factory.CreateDbContext())
        {
            AddLanguage(db, "ar", "Arabic", "العربية", "RTL", isDefault: true);
            AddLanguage(db, "en", "English", "English", "LTR");
            AddLanguage(db, "fr", "French", "Français", "LTR");
            AddLanguage(db, "de", "German", "Deutsch", "LTR");
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Sidebar_IdentityGovernance",
                Category = "Shared",
                SourceGroup = "Views/Shared/_Sidebar.cshtml",
                IsArchived = false,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(factory);
        var page = await service.GetPageAsync("fr", null, null, false, CancellationToken.None);

        var row = Assert.Single(page.Entries);
        Assert.False(row.IsMissing);
        Assert.False(row.IsInvalid);
        Assert.Equal("Gouvernance des identités et des accès", row.Value);
        Assert.Equal(4, row.LanguageCount);
        Assert.Equal(0, page.MissingCount);
    }

    [Fact]
    public async Task GetPageAsync_FlagsStoredKeyAsInvalidEvenWhenResourceFallbackExists()
    {
        var factory = new TestContextFactory();
        await using (var db = factory.CreateDbContext())
        {
            AddLanguage(db, "ar", "Arabic", "العربية", "RTL", isDefault: true);
            AddLanguage(db, "en", "English", "English", "LTR");
            AddLanguage(db, "fr", "French", "Français", "LTR");
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Sidebar_IdentityGovernance",
                Category = "Shared",
                SourceGroup = "Views/Shared/_Sidebar.cshtml",
                IsArchived = false,
                UpdatedAtUtc = DateTime.UtcNow
            });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "Sidebar_IdentityGovernance",
                CultureCode = "fr",
                Value = "Sidebar_IdentityGovernance",
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(factory);
        var page = await service.GetPageAsync("fr", null, null, true, CancellationToken.None);

        var row = Assert.Single(page.Entries);
        Assert.True(row.IsInvalid);
        Assert.False(row.IsMissing);
        Assert.Equal("Gouvernance des identités et des accès", row.Value);
        Assert.Equal(1, page.MissingCount);
    }

    [Fact]
    public async Task GetPageAsync_RecognizesFrenchOnlySatelliteResourceKeys()
    {
        var factory = new TestContextFactory();
        await using (var db = factory.CreateDbContext())
        {
            AddLanguage(db, "ar", "Arabic", "العربية", "RTL", isDefault: true);
            AddLanguage(db, "en", "English", "English", "LTR");
            AddLanguage(db, "fr", "French", "Français", "LTR");
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Buildings_Comparison",
                Category = "Shared",
                SourceGroup = "Resources/Shared.fr.resx",
                IsArchived = false,
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(factory);
        var page = await service.GetPageAsync("fr", null, null, false, CancellationToken.None);

        var row = Assert.Single(page.Entries);
        Assert.False(row.IsMissing);
        Assert.False(row.IsInvalid);
        Assert.Equal("Comparaison des immeubles", row.Value);
        Assert.Equal(3, row.LanguageCount);
        Assert.Equal(0, page.MissingCount);
    }

    [Fact]
    public void SourceScan_ExcludesDynamicLocalizationPrefixesAndReadsEveryJsonDictKey()
    {
        const string source = """
            @Loc.T("PlanFeature_" + featureKey)
            @Loc.T("PlanFeatureDescription_" + featureKey)
            @Loc.T("Platform_Tenant_Status_" + Model.Status)
            @Loc.T("Platform_Subscription_Status_" + status)
            @Loc.T("Platform_Membership_Status_" + member.Status)
            @Loc.T("Tenant_Role_" + roleName)
            @Loc.T("Platform_Save")
            Loc.Js("Js_Save_Completed")
            Loc.JsonDict("Js_First", "Js_Second", "Js_Third")
            """;

        var keys = LanguageAdministrationService.FindLiteralLocalizationKeys(source);

        Assert.Equal(
            new[] { "Js_First", "Js_Save_Completed", "Js_Second", "Js_Third", "Platform_Save" },
            keys.OrderBy(key => key));
        Assert.DoesNotContain("PlanFeature_", keys);
        Assert.DoesNotContain("PlanFeatureDescription_", keys);
        Assert.DoesNotContain("Platform_Tenant_Status_", keys);
        Assert.DoesNotContain("Platform_Subscription_Status_", keys);
        Assert.DoesNotContain("Platform_Membership_Status_", keys);
        Assert.DoesNotContain("Tenant_Role_", keys);
    }

    [Fact]
    public void SourceScan_ArchivesOnlyManifestKeysWithoutSourceResourceOrDynamicLookup()
    {
        var sourceKeys = new HashSet<string>(["Used_Literal"], StringComparer.OrdinalIgnoreCase);
        var resourceKeys = new HashSet<string>(["Resource_Backup"], StringComparer.OrdinalIgnoreCase);

        Assert.True(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("Legacy_Orphan", sourceKeys, resourceKeys));
        Assert.False(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("Used_Literal", sourceKeys, resourceKeys));
        Assert.False(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("Resource_Backup", sourceKeys, resourceKeys));
        Assert.False(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("Greeting_Morning", sourceKeys, resourceKeys));
        Assert.False(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("Backup_Collection_users", sourceKeys, resourceKeys));
        Assert.False(LanguageAdministrationService.ShouldArchiveVerifiedUnusedKey("PlanFeature_residents", sourceKeys, resourceKeys));
    }

    [Theory]
    [InlineData("PlanFeature_")]
    [InlineData("PlanFeatureDescription_")]
    [InlineData("Platform_Tenant_Status_")]
    [InlineData("Platform_Subscription_Status_")]
    [InlineData("Platform_Membership_Status_")]
    [InlineData("Tenant_Role_")]
    [InlineData("Greeting_")]
    [InlineData("Backup_Collection_")]
    public void SourceScan_RecognizesOnlyExactDynamicPrefixPlaceholders(string key)
    {
        Assert.True(LanguageAdministrationService.IsDynamicLocalizationPrefixPlaceholder(key));
        Assert.False(LanguageAdministrationService.IsDynamicLocalizationPrefixPlaceholder(key + "active"));
    }

    [Fact]
    public void ParseTranslationExcel_ReadsTheSixColumnWorkbook()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.Worksheets.Add("Translations");
        var headers = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        for (var column = 1; column <= headers.Length; column++) sheet.Cell(1, column).Value = headers[column - 1];
        sheet.Cell(2, 1).Value = "Dashboard_Welcome";
        sheet.Cell(2, 2).Value = "Views";
        sheet.Cell(2, 3).Value = "Home";
        sheet.Cell(2, 4).Value = "Welcome text";
        sheet.Cell(2, 5).Value = "ar";
        sheet.Cell(2, 6).Value = "أهلاً بك";
        using var output = new MemoryStream();
        workbook.SaveAs(output);

        var rows = LanguageAdministrationService.ParseTranslationExcel(output.ToArray());

        var row = Assert.Single(rows);
        Assert.Equal("Dashboard_Welcome", row.Key);
        Assert.Equal("ar", row.Culture);
        Assert.Equal("أهلاً بك", row.Value);
    }

    [Fact]
    public void ParseTranslationExcel_RejectsFormulaCells()
    {
        using var workbook = new ClosedXML.Excel.XLWorkbook();
        var sheet = workbook.Worksheets.Add("Translations");
        var headers = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        for (var column = 1; column <= headers.Length; column++) sheet.Cell(1, column).Value = headers[column - 1];
        sheet.Cell(2, 1).Value = "Dashboard_Welcome";
        sheet.Cell(2, 5).Value = "ar";
        sheet.Cell(2, 6).FormulaA1 = "1+1";
        using var output = new MemoryStream();
        workbook.SaveAs(output);

        Assert.Throws<InvalidDataException>(() =>
            LanguageAdministrationService.ParseTranslationExcel(output.ToArray()));
    }

    [Fact]
    public async Task PreviewExcelImport_ClassifiesChangesAndRejectsInvalidRowsWithoutSaving()
    {
        var factory = new TestContextFactory();
        await using (var db = factory.CreateDbContext())
        {
            AddLanguage(db, "ar", "Arabic", "العربية", "RTL", isDefault: true);
            AddLanguage(db, "en", "English", "English", "LTR");
            db.TranslationEntries.Add(new TranslationEntryEntity
            {
                Key = "Existing_Key", Category = "Shared", SourceGroup = "Tests",
                IsArchived = false, UpdatedAtUtc = DateTime.UtcNow
            });
            db.TranslationValues.Add(new TranslationValueEntity
            {
                Key = "Existing_Key", CultureCode = "ar", Value = "قيمة موجودة",
                UpdatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }

        var rows = new[]
        {
            new TranslationImportRow("Existing_Key", "Shared", "Tests", "", "ar", "قيمة موجودة"),
            new TranslationImportRow("New_Key", "Shared", "Tests", "", "en", "New value"),
            new TranslationImportRow("Blank_Key", "Shared", "Tests", "", "en", ""),
            new TranslationImportRow("Bad_Culture", "Shared", "Tests", "", "xx", "Value"),
            new TranslationImportRow("New_Key", "Shared", "Tests", "", "en", "Duplicate")
        };

        var preview = await CreateService(factory).PreviewExcelImportAsync(rows, new string('A', 64), CancellationToken.None);

        Assert.Equal(5, preview.TotalRows);
        Assert.Equal(1, preview.CreateCount);
        Assert.Equal(0, preview.UpdateCount);
        Assert.Equal(1, preview.UnchangedCount);
        Assert.Equal(1, preview.SkippedCount);
        Assert.Equal(2, preview.InvalidCount);
        await using var verify = factory.CreateDbContext();
        Assert.False(await verify.TranslationEntries.AnyAsync(entry => entry.Key == "New_Key"));
    }

    private static LanguageAdministrationService CreateService(TestContextFactory factory) =>
        new(factory, new Mock<IAuditLogger>().Object, NullLogger<LanguageAdministrationService>.Instance);

    private static void AddLanguage(AppDbContext db, string culture, string english, string native, string direction, bool isDefault = false)
    {
        db.Languages.Add(new LanguageEntity
        {
            CultureCode = culture,
            EnglishName = english,
            NativeName = native,
            Direction = direction,
            IsEnabled = true,
            IsDefault = isDefault
        });
    }

    private sealed class TestContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .Options;

        public AppDbContext CreateDbContext() => new(_options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }
}
