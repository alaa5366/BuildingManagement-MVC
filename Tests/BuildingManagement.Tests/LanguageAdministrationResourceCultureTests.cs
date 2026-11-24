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
    public void FrenchOnlyResourceKeys_AreLoadedFromTheFrenchSatelliteAssembly()
    {
        Assert.Equal(
            "Comparaison des immeubles",
            Loc.GetExactCultureResourceValue("Buildings_Comparison", "fr"));
        Assert.Equal(
            "Espace client",
            Loc.GetExactCultureResourceValue("UserGuide_TenantWorkspace", "fr"));
    }

    [Fact]
    public void FrenchResourceSet_ContainsUsableValuesForEveryDeclaredKey()
    {
        var manager = new ResourceManager("BuildingManagementMvc.Resources.Shared", typeof(Loc).Assembly);
        var french = manager.GetResourceSet(
            CultureInfo.GetCultureInfo("fr"),
            createIfNotExists: true,
            tryParents: false);
        Assert.NotNull(french);

        foreach (System.Collections.DictionaryEntry entry in french!)
        {
            if (entry.Value is not string value)
                continue;

            var key = (string)entry.Key;
            Assert.True(
                Loc.IsUsableRuntimeTranslation(key, value),
                $"French resource is invalid for {key}: {value}");
            Assert.Equal(value, Loc.GetExactCultureResourceValue(key, "fr"));
        }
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
    [Theory]
    [InlineData("Mfa_Disable_Not_Allowed")]
    [InlineData("Mfa_Enrollment_Expired_Sign_In_Again")]
    [InlineData("Mfa_Invalid_Code_Try_Again")]
    [InlineData("Mfa_Admin_Security_Requirement")]
    [InlineData("Mfa_Authenticator_Setup_Qr_Alt")]
    [InlineData("Mfa_Cancel_And_Return_To_Sign_In")]
    [InlineData("Mfa_Confirm_And_Enable")]
    [InlineData("Mfa_Confirm_Setup_Instructions")]
    [InlineData("Mfa_Enrollment_Expiry_Notice")]
    [InlineData("Mfa_Mandatory_Enrollment_Notice")]
    [InlineData("Mfa_Manual_Setup_Key")]
    [InlineData("Mfa_Open_Authenticator_Instructions")]
    [InlineData("Mfa_Scan_Qr_Instructions")]
    [InlineData("Mfa_Setup_Authenticator_App")]
    [InlineData("Mfa_Setup_Title")]
    [InlineData("Mfa_Six_Digit_Verification_Code")]
    public void ArabicMfaResources_AreValid(string key)
    {
        var value = Loc.GetExactCultureResourceValue(key, "ar");
        Assert.False(string.IsNullOrWhiteSpace(value), $"Arabic resource is missing for {key}.");
        Assert.True(Loc.IsUsableRuntimeTranslation(key, value), $"Arabic resource is corrupted for {key}: {value}");
    }

    [Fact]
    public void ResourceScan_UsesVerifiedResourceToRepairCorruptedStoredTranslation()
    {
        const string corrupted = "ظ„ط§ ظٹظ…ظƒظ†";
        const string resourceValue = "لا يمكن تعطيل المصادقة الثنائية";
        Assert.Equal(resourceValue,
            LanguageAdministrationService.ResolveResourceScanValue("Mfa_Disable_Not_Allowed", corrupted, resourceValue));
    }

    [Fact]
    public void ResourceScan_PreservesUsableStoredTranslation()
    {
        Assert.Equal("Traduction personnalisée",
            LanguageAdministrationService.ResolveResourceScanValue("Sample_Key", "Traduction personnalisée", "Resource fallback"));
    }

    [Fact]
    public void ResourceScan_DoesNotPromoteCorruptedResourceValue()
    {
        const string corrupted = "ظ„ط§ ظٹظ…ظƒظ†";
        Assert.Null(LanguageAdministrationService.ResolveResourceScanValue("Sample_Key", null, corrupted));
    }

    [Fact]
    public void LanguageEditor_PrefersValidResourceWhenStoredTranslationIsCorrupted()
    {
        const string corrupted = "ظ„ط§ ظٹظ…ظƒظ† طھط¹ط·ظٹظ„";
        const string validArabic = "لا يمكن تعطيل المصادقة الثنائية";
        Assert.Equal(validArabic,
            LanguageAdministrationService.ResolveAdminDisplayValue("Mfa_Disable_Not_Allowed", corrupted, validArabic));
    }

    [Fact]
    public void LanguageEditor_PreservesValidStoredTranslationOverResource()
    {
        Assert.Equal("Une valeur correcte",
            LanguageAdministrationService.ResolveAdminDisplayValue("Sample_Key", "Une valeur correcte", "A fallback"));
    }

    [Fact]
    public void LanguageEditor_ShowsInvalidStoredValueWhenNoUsableFallbackExists()
    {
        const string corrupted = "ظ„ط§ ظٹظ…ظƒظ†";
        Assert.Equal(corrupted,
            LanguageAdministrationService.ResolveAdminDisplayValue("Sample_Key", corrupted, null));
    }

    [Fact]
    public void FrenchAndArabicAndGermanResources_CoverEveryNeutralKeyAndPreserveFormatArguments()
    {
        var manager = new ResourceManager("BuildingManagementMvc.Resources.Shared", typeof(Loc).Assembly);
        var neutral = manager.GetResourceSet(CultureInfo.InvariantCulture, createIfNotExists: true, tryParents: false);
        Assert.NotNull(neutral);

        foreach (var cultureName in new[] { "ar", "fr", "de" })
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            var resources = manager.GetResourceSet(culture, createIfNotExists: true, tryParents: false);
            Assert.NotNull(resources);

            foreach (System.Collections.DictionaryEntry entry in neutral!)
            {
                if (entry.Value is not string sourceValue)
                    continue;

                var key = (string)entry.Key;
                var translatedValue = resources!.GetString(key);
                Assert.False(string.IsNullOrWhiteSpace(translatedValue), $"{cultureName} translation is missing for {key}.");
                Assert.True(Loc.IsUsableRuntimeTranslation(key, translatedValue), $"{cultureName} translation is invalid for {key}.");

                var sourceArguments = Regex.Matches(sourceValue, @"\{\d+(?::[^}]+)?\}")
                    .Select(match => match.Value).OrderBy(value => value).ToArray();
                var translatedArguments = Regex.Matches(translatedValue!, @"\{\d+(?::[^}]+)?\}")
                    .Select(match => match.Value).OrderBy(value => value).ToArray();
                Assert.Equal(sourceArguments, translatedArguments);
            }
        }
    }

    [Theory]
    [InlineData("ar")]
    [InlineData("en")]
    [InlineData("fr")]
    [InlineData("de")]
    public void OperationalAndCommonLabels_AreAvailableInEverySupportedCulture(string culture)
    {
        var keys = new[]
        {
            "Rows", "Operation", "Buildings_Comparison", "Enabled", "Time", "Migration",
            "Application_Logs_Description", "View_Application_Logs", "View_Application_Logs_Desc"
        };

        foreach (var key in keys)
        {
            var value = Loc.GetExactCultureResourceValue(key, culture);
            Assert.True(Loc.IsUsableRuntimeTranslation(key, value), $"{key} is missing or invalid for {culture}.");
        }
    }

    [Fact]
    public void VerifiedUnusedLegacyFrenchKeys_AreNoLongerLoaded()
    {
        foreach (var key in new[]
        {
            "Nav_Storage_Status", "Cleanup_Data_Title", "Sync_QrPresence_Title", "Migrate_Pins_Title"
        })
        {
            Assert.Null(Loc.GetExactCultureResourceValue(key, "fr"));
        }
    }


}
