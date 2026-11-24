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
        Assert.Equal(1, row.LanguageCount);
        Assert.Equal(0, page.MissingCount);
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
