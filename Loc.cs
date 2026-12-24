using System.Globalization;
using System.Resources;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Web;

namespace BuildingManagementMvc;

// ✅ نقطة الترجمة الوحيدة في التطبيق.
// - T("Key") / T("Key", args) بترجع النص بلغة الـ request الحالية (ar / en) من Resources/Shared.*.resx
// - لو المفتاح مش موجود بترجع المفتاح نفسه (بيبان في الشاشة بدل ما يطلع فاضي)
// - static عشان تشتغل في الـ Views والـ Controllers والـ Services (وحتى الـ static methods) من غير حقن
/// <summary>
/// Static localization helper. <c>T</c> returns a translated string for the current UI culture and <c>Js</c> returns one that is safe inside a JavaScript string.
/// </summary>
public static class Loc
{
    private static readonly ResourceManager Rm =
        new("BuildingManagementMvc.Resources.Shared", typeof(Loc).Assembly);

    // Runtime translations are database-backed and may outlive a resource-file repair.
    // Detect UTF-8 bytes that were decoded using a legacy code page (for example: ط§ظ„ظ†...).
    // The mojibake markers have a non-Arabic character immediately after ط or ظ.
    private static readonly Regex MojibakePattern = new(
        @"(?:[طظ][\u0080-\u00FF]){1,}|(?:Ã[\u0080-\u00BF]|Â[\u0080-\u00BF]|Ø[\u0080-\u00FF]|Ù[\u0080-\u00FF])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex ReplacementQuestionPattern = new(
        @"\?{3,}", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Returns the t.
    /// </summary>
    internal static bool IsUsableRuntimeTranslation(string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return false;
        var candidate = value.Trim();
        if (key.Contains('_') && string.Equals(candidate, key, StringComparison.OrdinalIgnoreCase)) return false;
        return !MojibakePattern.IsMatch(candidate)
            && !ReplacementQuestionPattern.IsMatch(candidate)
            && !candidate.Contains('\uFFFD');
    }

    private static string? ReadSatelliteResourceValue(CultureInfo culture, string key)
    {
        try
        {
            var satellite = typeof(Loc).Assembly.GetSatelliteAssembly(culture);
            var resourceNames = satellite.GetManifestResourceNames()
                .Where(name => name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)
                    && name.Contains(Rm.BaseName, StringComparison.OrdinalIgnoreCase))
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase);

            foreach (var resourceName in resourceNames)
            {
                using var stream = satellite.GetManifestResourceStream(resourceName);
                if (stream is null) continue;
                using var reader = new ResourceReader(stream);
                var entries = reader.GetEnumerator();
                while (entries.MoveNext())
                {
                    if (entries.Key is string resourceKey
                        && string.Equals(resourceKey, key, StringComparison.Ordinal))
                        return entries.Value as string;
                }
            }
        }
        // Resource probe: an unknown or unloadable satellite assembly simply falls back to null.
        catch (CultureNotFoundException) { }
        catch (System.IO.FileNotFoundException) { }
        catch (FileLoadException) { }
        catch (BadImageFormatException) { }

        return null;
    }

    /// <summary>Reads a resource value from the selected culture or its parents, excluding neutral fallback.</summary>
    public static string? GetExactCultureResourceValue(string key, string culture)
    {
        try
        {
            var current = CultureInfo.GetCultureInfo(culture);
            while (!string.IsNullOrEmpty(current.Name))
            {
                // Read the satellite assembly directly first. This avoids losing
                // culture-specific values when ResourceManager's resource-set cache
                // has not materialized a satellite set in test/administration paths.
                var satelliteValue = ReadSatelliteResourceValue(current, key);
                if (!string.IsNullOrWhiteSpace(satelliteValue)) return satelliteValue;

                var set = Rm.GetResourceSet(current, createIfNotExists: true, tryParents: false);
                var value = set?.GetString(key, ignoreCase: false);
                if (!string.IsNullOrWhiteSpace(value)) return value;
                current = current.Parent;
            }
        }
        // Resource probe: missing cultures or manifest resources fall back to the neutral set.
        catch (CultureNotFoundException) { }
        catch (MissingManifestResourceException) { }

        // Shared.resx is the application's neutral English resource; count it as
        // English coverage, but do not mistake it for a translation in other cultures.
        if (culture.StartsWith("en", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                var neutralSet = Rm.GetResourceSet(
                    CultureInfo.InvariantCulture,
                    createIfNotExists: true,
                    tryParents: false);
                var neutralValue = neutralSet?.GetString(key, ignoreCase: false);
                if (!string.IsNullOrWhiteSpace(neutralValue)) return neutralValue;
            }
            catch (MissingManifestResourceException) { /* no neutral manifest available */ }
        }
        return null;
    }

    /// <summary>Resolves the localization precedence independently of the resource manager.</summary>
    internal static string ResolveTranslationValue(string key, string? cultureRuntime, string? cultureResource,
        string? configuredFallback, string? neutralResource, string? defaultRuntime)
    {
        if (IsUsableRuntimeTranslation(key, cultureRuntime)) return cultureRuntime!.Trim();
        if (IsUsableRuntimeTranslation(key, cultureResource)) return cultureResource!.Trim();
        if (IsUsableRuntimeTranslation(key, configuredFallback)) return configuredFallback!.Trim();
        if (IsUsableRuntimeTranslation(key, neutralResource)) return neutralResource!.Trim();
        if (IsUsableRuntimeTranslation(key, defaultRuntime)) return defaultRuntime!.Trim();
        return key;
    }

    /// <summary>
    /// Returns the localized value for a resource key using the current UI culture,
    /// runtime translations, and the configured fallback culture.
    /// </summary>
    /// <param name="key">The resource key to translate.</param>
    /// <returns>The best available translated value, or the key when no translation exists.</returns>
    public static string T(string key)
    {
        try
        {
            var culture = CultureInfo.CurrentUICulture;
            var cultureRuntime = BuildingManagementMvc.Services.LanguageAdministrationService.GetRuntime(key, culture.Name);
            var cultureResource = GetExactCultureResourceValue(key, culture.Name);
            var configuredFallback = BuildingManagementMvc.Services.LanguageAdministrationService.GetFallbackRuntime(key, culture.Name);
            var neutralResource = Rm.GetString(key, CultureInfo.InvariantCulture);
            var defaultRuntime = BuildingManagementMvc.Services.LanguageAdministrationService.GetDefaultRuntime(key);
            return ResolveTranslationValue(key, cultureRuntime, cultureResource, configuredFallback, neutralResource, defaultRuntime);
        }
        catch (MissingManifestResourceException)
        {
            return key;
        }
    }

    /// <summary>
    /// Returns the t.
    /// </summary>
    public static string T(string key, params object?[] args)
    {
        var format = T(key);
        if (args == null || args.Length == 0) return format;
        try
        {
            return string.Format(CultureInfo.CurrentCulture, format, args);
        }
        catch (FormatException)
        {
            return format;
        }
    }

    // للاستخدام جوه JavaScript (داخل سكريبت أو onclick): بيعمل escape للنص
    /// <summary>
    /// Returns the js.
    /// </summary>
    public static string Js(string key, params object?[] args) =>
        HttpUtility.JavaScriptStringEncode(T(key, args));

    // للـ JavaScript الثابت (wwwroot/js): بيطلّع JSON بالمفاتيح المطلوبة بلغة الـ request
    // الاستخدام في الـ View: <script>window.I18N = Object.assign(window.I18N || {}, @Html.Raw(Loc.JsonDict("Js_Close")));</script>
    /// <summary>
    /// Returns the JSON dict.
    /// </summary>
    public static string JsonDict(params string[] keys)
    {
        var d = new Dictionary<string, string>();
        foreach (var k in keys) d[k] = T(k);
        return JsonSerializer.Serialize(d);
    }
}
