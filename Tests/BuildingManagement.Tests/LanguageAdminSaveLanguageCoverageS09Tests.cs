using BuildingManagementMvc;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the validation, default-language, fallback-cycle and persistence branches
/// of <see cref="LanguageAdministrationService.SaveLanguageAsync"/> against an
/// in-memory database.
/// </summary>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminSaveLanguageCoverageS09Tests
{
    [Theory]
    [InlineData("bad culture!")]
    [InlineData("")]
    [InlineData("zz")]
    public async Task SaveLanguageAsync_RejectsMalformedOrUnknownCultureCodes(string culture)
    {
        var (service, _, _) = CreateService();

        var result = await service.SaveLanguageAsync(culture, "English", "English", "LTR",
            null, null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_InvalidCulture"), result.Message);
    }

    [Theory]
    [InlineData("", "Native", "LTR")]
    [InlineData("English", "  ", "LTR")]
    [InlineData("English", "Native", "rtl")]
    public async Task SaveLanguageAsync_RejectsIncompleteDetails(string english, string native, string direction)
    {
        var (service, _, _) = CreateService();

        var result = await service.SaveLanguageAsync("en", english, native, direction,
            null, null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_InvalidLanguageDetails"), result.Message);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("bad!")]
    public async Task SaveLanguageAsync_RejectsInvalidFallbackCultures(string fallback)
    {
        var (service, _, _) = CreateService();

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            fallback, null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_InvalidFallback"), result.Message);
    }

    [Fact]
    public async Task SaveLanguageAsync_RejectsADisabledDefault()
    {
        var (service, _, _) = CreateService();

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            null, null, enabled: false, isDefault: true, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_DefaultDisabled"), result.Message);
    }

    [Fact]
    public async Task SaveLanguageAsync_RejectsAFallbackThatIsNotEnabled()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, Language("fr", enabled: false));

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            "fr", null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_FallbackUnavailable"), result.Message);
    }

    [Fact]
    public async Task SaveLanguageAsync_CreatesLanguageAndNormalizesOptionalFields()
    {
        var (service, audit, factory) = CreateService();
        await SeedAsync(factory, Language("ar", isDefault: true), Language("en"));

        var result = await service.SaveLanguageAsync("fr", "  French  ", " Français ", "LTR",
            "   ", "  FR  ", enabled: true, isDefault: false, sortOrder: 20_000, actor: "tester", CancellationToken.None);

        Assert.True(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_LanguageSaved"), result.Message);
        await using var db = factory.CreateDbContext();
        var saved = await db.Languages.SingleAsync(language => language.CultureCode == "fr");
        Assert.Equal("French", saved.EnglishName);
        Assert.Equal("Français", saved.NativeName);
        Assert.Equal("LTR", saved.Direction);
        Assert.Null(saved.FallbackCulture);
        Assert.Equal("FR", saved.Flag);
        Assert.Equal(10_000, saved.SortOrder);
        Assert.True(saved.IsEnabled);
        Assert.False(saved.IsDefault);
        Assert.Equal("tester", saved.UpdatedBy);
        Assert.NotEqual(default, saved.UpdatedAtUtc);
        audit.Verify(log => log.LogAsync("Language.Configuration.Updated", null, null, "tester",
            "superadmin", It.IsAny<object?>(), "info"), Times.Once);
    }

    [Fact]
    public async Task SaveLanguageAsync_UpdatesAnExistingLanguage()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, new LanguageEntity
        {
            CultureCode = "ar", EnglishName = "Old", NativeName = "قديم", Direction = "LTR",
            IsEnabled = true, IsDefault = true
        });

        var result = await service.SaveLanguageAsync("ar", "Arabic", "العربية", "RTL",
            null, "SA", enabled: true, isDefault: true, sortOrder: 3, actor: "tester", CancellationToken.None);

        Assert.True(result.Success);
        await using var db = factory.CreateDbContext();
        var saved = await db.Languages.SingleAsync();
        Assert.Equal("Arabic", saved.EnglishName);
        Assert.Equal("العربية", saved.NativeName);
        Assert.Equal("RTL", saved.Direction);
        Assert.Equal("SA", saved.Flag);
        Assert.Equal(3, saved.SortOrder);
        Assert.True(saved.IsDefault);
    }

    [Fact]
    public async Task SaveLanguageAsync_PromotesANewDefaultAndClearsThePreviousOne()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, Language("ar"), Language("en", isDefault: true));

        var result = await service.SaveLanguageAsync("ar", "Arabic", "Arabic", "RTL",
            null, null, enabled: true, isDefault: true, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.True(result.Success);
        await using var db = factory.CreateDbContext();
        Assert.True((await db.Languages.SingleAsync(language => language.CultureCode == "ar")).IsDefault);
        Assert.False((await db.Languages.SingleAsync(language => language.CultureCode == "en")).IsDefault);
    }

    [Fact]
    public async Task SaveLanguageAsync_RejectsUnsettingTheOnlyDefault()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, Language("ar", isDefault: true));

        var result = await service.SaveLanguageAsync("ar", "Arabic", "Arabic", "RTL",
            null, null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_DefaultReplacementRequired"), result.Message);
    }

    [Fact]
    public async Task SaveLanguageAsync_AllowsUnsettingADefaultWhenAnotherDefaultExists()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, Language("ar", isDefault: true), Language("en", isDefault: true));

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            null, null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.True(result.Success);
        await using var db = factory.CreateDbContext();
        Assert.False((await db.Languages.SingleAsync(language => language.CultureCode == "en")).IsDefault);
        Assert.True((await db.Languages.SingleAsync(language => language.CultureCode == "ar")).IsDefault);
    }

    [Fact]
    public async Task SaveLanguageAsync_RejectsAFallbackCycle()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory,
            Language("ar", isDefault: true, fallback: "en"),
            Language("en", fallback: "ar"));

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            "ar", null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.False(result.Success);
        Assert.Equal(Loc.T("LanguageAdmin_FallbackCycle"), result.Message);
    }

    [Fact]
    public async Task SaveLanguageAsync_AcceptsAFallbackChainWithoutACycle()
    {
        var (service, _, factory) = CreateService();
        await SeedAsync(factory, Language("ar", isDefault: true), Language("en"));

        var result = await service.SaveLanguageAsync("en", "English", "English", "LTR",
            "ar", null, enabled: true, isDefault: false, sortOrder: 0, actor: "tester", CancellationToken.None);

        Assert.True(result.Success);
        await using var db = factory.CreateDbContext();
        Assert.Equal("ar", (await db.Languages.SingleAsync(language => language.CultureCode == "en")).FallbackCulture);
    }

    private static (LanguageAdministrationService Service, Mock<IAuditLogger> Audit, LanguageAdminInMemoryFactoryCoverageS09 Factory) CreateService()
    {
        var factory = new LanguageAdminInMemoryFactoryCoverageS09();
        var audit = new Mock<IAuditLogger>();
        var service = new LanguageAdministrationService(factory, audit.Object,
            NullLogger<LanguageAdministrationService>.Instance);
        return (service, audit, factory);
    }

    private static async Task SeedAsync(LanguageAdminInMemoryFactoryCoverageS09 factory, params LanguageEntity[] languages)
    {
        await using var db = factory.CreateDbContext();
        db.Languages.AddRange(languages);
        await db.SaveChangesAsync();
    }

    private static LanguageEntity Language(string culture, bool enabled = true, bool isDefault = false, string? fallback = null) => new()
    {
        CultureCode = culture,
        EnglishName = culture,
        NativeName = culture,
        Direction = "LTR",
        FallbackCulture = fallback,
        IsEnabled = enabled,
        IsDefault = isDefault
    };
}
