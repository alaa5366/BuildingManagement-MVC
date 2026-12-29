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

    [Fact]
    public void Every_Arabic_static_text_in_mobile_pages_has_a_catalog_entry()
    {
        var root = new DirectoryInfo(Directory.GetCurrentDirectory());
        while (root is not null &&
               !Directory.Exists(Path.Combine(root.FullName, "src", "BuildingManagement.Mobile", "Pages")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        var pagesPath = Path.Combine(root!.FullName, "src", "BuildingManagement.Mobile", "Pages");
        var arabicTextPattern = new System.Text.RegularExpressions.Regex(
            "Text=\\\"([^\\\"]*[\\u0600-\\u06FF][^\\\"]*)\\\"",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        var unmapped = Directory.GetFiles(pagesPath, "*.xaml", SearchOption.AllDirectories)
            .Select(File.ReadAllText)
            .SelectMany(content => arabicTextPattern.Matches(content).Cast<System.Text.RegularExpressions.Match>())
            .Select(match => match.Groups[1].Value)
            .Distinct(StringComparer.Ordinal)
            .Where(text => !MobileTranslationCatalog.KnownTexts.Contains(text))
            .ToArray();

        Assert.Empty(unmapped);
    }
}
