using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

/// <summary>Applies <see cref="MobileTranslationCatalog"/> to the current UI language.</summary>
public static class MobileStrings
{
    public static string T(string arabic) =>
        MobileTranslationCatalog.Resolve(arabic, MobileLocalization.CurrentLanguage);
}
