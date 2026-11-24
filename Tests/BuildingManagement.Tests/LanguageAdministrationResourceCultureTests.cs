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