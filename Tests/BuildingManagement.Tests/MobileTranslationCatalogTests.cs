using BuildingManagement.Mobile.Contracts;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class MobileTranslationCatalogTests
{
    [Theory]
    [InlineData("ar")]
    [InlineData("AR")]
    public void Resolve_ReturnsArabicSourceForArabic(string language)
    {
        Assert.Equal("الرئيسية", MobileTranslationCatalog.Resolve("الرئيسية", language));
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Resolve_ReturnsArabicSourceForEmptyInput(string? arabic)
    {
        Assert.Equal(arabic, MobileTranslationCatalog.Resolve(arabic!, "en"));
    }

    [Theory]
    [InlineData("en", "Home")]
    [InlineData("fr", "Accueil")]
    [InlineData("de", "Startseite")]
    [InlineData("es", "Home")]
    public void Resolve_PicksTheTranslationForKnownLanguage(string language, string expected)
    {
        Assert.Equal(expected, MobileTranslationCatalog.Resolve("الرئيسية", language));
    }

    [Fact]
    public void Resolve_FallsBackToSourceForUnknownText()
    {
        Assert.Equal("نص غير معروف", MobileTranslationCatalog.Resolve("نص غير معروف", "en"));
    }

    [Fact]
    public void KnownTexts_AllHaveNonEmptyTranslationsInEveryLanguage()
    {
        Assert.NotEmpty(MobileTranslationCatalog.KnownTexts);
        foreach (var text in MobileTranslationCatalog.KnownTexts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text));
            foreach (var language in new[] { "en", "fr", "de" })
            {
                var resolved = MobileTranslationCatalog.Resolve(text, language);
                Assert.False(string.IsNullOrWhiteSpace(resolved), $"{language} translation missing for '{text}'.");
            }
        }
    }

    [Fact]
    public void KnownTexts_AreDistinct()
    {
        var texts = MobileTranslationCatalog.KnownTexts;
        Assert.Equal(texts.Count, texts.Distinct(StringComparer.Ordinal).Count());
    }
}
