using System.Globalization;
using System.Resources;
using System.Text.RegularExpressions;
using BuildingManagementMvc;
using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class LanguageAdministrationResourceCultureTests
{
    [Theory]
    [InlineData("Shared", "en")]
    [InlineData("Shared.en", "en")]
    [InlineData("Shared.ar", "ar")]
    [InlineData("Shared.fr", "fr")]
    [InlineData("Shared.de", "de")]
    [InlineData("Shared.es-MX", "es-MX")]
    public void ResolveResourceCultureCode_MapsNeutralResourceToEnglish(string resourceName, string expected)
    {
        Assert.Equal(expected, LanguageAdministrationService.ResolveResourceCultureCode(resourceName));
    }
    [Theory]
    [InlineData("Nav_Home", "Nav_Home", false)]
    [InlineData("Nav_Home", "Home", true)]
    [InlineData("Nav_Home", "الرئيسية", true)]
    [InlineData("Nav_Home", "", false)]
    [InlineData("Nav_Home", null, false)]
    public void RuntimeTranslation_RejectsMissingOrUnresolvedKeys(string key, string? value, bool expected)
    {
        Assert.Equal(expected, BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, value));
    }
    [Theory]
    [InlineData("Save_Failed", "فشل الحفظ:", true)]
    [InlineData("Broken_Key", "ط§ظ„ط­ظفظ", false)]
    [InlineData("Nav_Home", "Nav_Home", false)]
    public void RuntimeTranslation_DetectsCorruptionWithoutRejectingArabicPunctuation(string key, string? value, bool expected)
    {
        Assert.Equal(expected, Loc.IsUsableRuntimeTranslation(key, value));
    }

    [Fact]
    public void EnglishCultureCoverage_IncludesNeutralEnglishResources()
    {
        // This key is a real application resource in Shared.resx and is intentionally
        // absent from Shared.en.resx, so English must resolve it from the neutral set.
        Assert.Equal(
            "Email or phone number is required",
            Loc.GetExactCultureResourceValue("Validation_IdentifierRequired", "en"));
    }

    [Fact]
    public void RuntimeResolution_PrefersRequestedCultureResourceBeforeConfiguredOrDefaultRuntime()
    {
        var value = Loc.ResolveTranslationValue("Nav_Home", null, "Accueil", "الرئيسية", "Home", "الرئيسية");
        Assert.Equal("Accueil", value);
    }

    [Fact]
    public void RuntimeResolution_UsesNeutralEnglishResourceBeforeDefaultDatabaseTranslation()
    {
        var value = Loc.ResolveTranslationValue("Nav_Home", null, null, null, "Home", "الرئيسية");
        Assert.Equal("Home", value);
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("de")]
    public void SidebarAndLanguageAdministrationResources_ArePresentForEverySupportedCulture(string culture)
    {
        var keys = new[]
        {
            "Sidebar_IdentityGovernance", "Sidebar_AccountCenterPin", "Sidebar_ResidentAccounts",
            "Sidebar_LanguageManagement", "Sidebar_SystemHealth", "Sidebar_ToggleMenu", "Sidebar_SelectLanguage",
            "LanguageAdmin_Title", "LanguageAdmin_Description", "LanguageAdmin_MissingOrInvalid",
            "LanguageAdmin_ScanCompleted", "LanguageAdmin_TranslationInvalid"
        };

        foreach (var key in keys)
        {
            var value = Loc.GetExactCultureResourceValue(key, culture);
            Assert.False(string.IsNullOrWhiteSpace(value), $"{key} is missing for {culture}.");
            Assert.NotEqual(key, value);
        }
    }

    [Theory]
    [InlineData("ar", "حوكمة الهوية والصلاحيات")]
    [InlineData("en", "Identity & Access Governance")]
    [InlineData("fr", "Gouvernance des identités et des accès")]
    [InlineData("de", "Identitäts- und Zugriffsverwaltung")]
    public void SidebarLabels_AreAvailableInEverySupportedCulture(string culture, string expected)
    {
        var previousCulture = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(culture);
            Assert.Equal(expected, Loc.T("Sidebar_IdentityGovernance"));
            Assert.NotEqual("Sidebar_SystemHealth", Loc.T("Sidebar_SystemHealth"));
        }
        finally
        {
            CultureInfo.CurrentUICulture = previousCulture;
        }
    }
    [Fact]
    public void GermanResources_CoverEveryNeutralApplicationKeyAndPreserveFormatArguments()
    {
        var manager = new ResourceManager("BuildingManagementMvc.Resources.Shared", typeof(Loc).Assembly);
        var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        var german = manager.GetResourceSet(CultureInfo.GetCultureInfo("de"), createIfNotExists: true, tryParents: false);

        Assert.NotNull(neutral);
        Assert.NotNull(german);

        foreach (System.Collections.DictionaryEntry entry in neutral!)
        {
            if (entry.Value is not string sourceValue)
                continue;

            var key = (string)entry.Key;
            var germanValue = german!.GetString(key);
            Assert.False(string.IsNullOrWhiteSpace(germanValue), $"German translation is missing for {key}.");

            var sourceArguments = Regex.Matches(sourceValue, @"\\{\\d+(?::[^}]+)?\\}")
                .Select(match => match.Value).OrderBy(value => value).ToArray();
            var germanArguments = Regex.Matches(germanValue!, @"\\{\\d+(?::[^}]+)?\\}")
                .Select(match => match.Value).OrderBy(value => value).ToArray();
            Assert.Equal(sourceArguments, germanArguments);
        }
    }

}
