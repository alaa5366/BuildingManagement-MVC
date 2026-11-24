using System.Globalization;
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
        Assert.Equal(
            Loc.GetExactCultureResourceValue("Name1", ""),
            Loc.GetExactCultureResourceValue("Name1", "en"));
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
}