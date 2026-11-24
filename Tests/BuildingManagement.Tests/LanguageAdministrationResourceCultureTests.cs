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
}