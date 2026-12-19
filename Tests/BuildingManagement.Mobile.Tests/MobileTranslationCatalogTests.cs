using BuildingManagement.Mobile.Contracts;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

public sealed class MobileTranslationCatalogTests
{
    [Fact]
    public void Every_entry_is_translated_in_all_supported_languages()
    {
        foreach (var source in MobileTranslationCatalog.KnownTexts)
        {
            Assert.False(string.IsNullOrWhiteSpace(MobileTranslationCatalog.Resolve(source, "en")), "en: " + source);
            Assert.False(string.IsNullOrWhiteSpace(MobileTranslationCatalog.Resolve(source, "fr")), "fr: " + source);
            Assert.False(string.IsNullOrWhiteSpace(MobileTranslationCatalog.Resolve(source, "de")), "de: " + source);
        }
    }

    [Fact]
    public void Arabic_returns_the_source_text() =>
        Assert.Equal("المحفظة", MobileTranslationCatalog.Resolve("المحفظة", "ar"));

    [Fact]
    public void Unknown_text_falls_back_to_the_source() =>
        Assert.Equal("نص غير معروف", MobileTranslationCatalog.Resolve("نص غير معروف", "en"));

    [Theory]
    [InlineData("المحفظة", "en", "Wallet")]
    [InlineData("المحفظة", "fr", "Portefeuille")]
    [InlineData("المحفظة", "de", "Geldbörse")]
    [InlineData("الإشعارات", "en", "Notifications")]
    [InlineData("تحديث", "fr", "Actualiser")]
    public void Known_texts_resolve(string source, string language, string expected) =>
        Assert.Equal(expected, MobileTranslationCatalog.Resolve(source, language));

    [Fact]
    public void Catalog_covers_a_broad_set_of_texts() =>
        Assert.True(MobileTranslationCatalog.KnownTexts.Count >= 200);

    [Fact]
    public void Empty_text_returns_empty() =>
        Assert.Equal("", MobileTranslationCatalog.Resolve("", "en"));
}
