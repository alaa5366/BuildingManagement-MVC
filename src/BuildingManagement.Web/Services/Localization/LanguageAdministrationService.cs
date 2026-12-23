using System.Globalization;
using System.Text.RegularExpressions;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Localization;
using ClosedXML.Excel;

namespace BuildingManagementMvc.Services;

/// <summary>LanguageAdminRow coordinates the corresponding application functionality.</summary>
public sealed record LanguageAdminRow(string CultureCode, string EnglishName, string NativeName, string Direction, string? FallbackCulture, string? Flag, bool IsEnabled, bool IsDefault, int SortOrder);
/// <summary>TranslationAdminRow coordinates the corresponding application functionality.</summary>
public sealed record TranslationAdminRow(string Key, string Category, string SourceGroup, string? Description, string Value, bool IsMissing, bool IsInvalid, int LanguageCount);
/// <summary>Enabled language option used by the shared language selector.</summary>
public sealed record LanguageOptionRow(string CultureCode, string EnglishName, string NativeName, string Direction, string? Flag);
/// <summary>TranslationGroupRow coordinates the corresponding application functionality.</summary>
public sealed record TranslationGroupRow(string Category, string SourceGroup, int Total, int Missing);
/// <summary>TranslationImportRow coordinates the corresponding application functionality.</summary>
public sealed record TranslationImportRow(string Key,string Category,string SourceGroup,string Description,string Culture,string Value);
/// <summary>LanguageAdminPage coordinates the corresponding application functionality.</summary>
public sealed record LanguageAdminPage(IReadOnlyList<LanguageAdminRow> Languages, IReadOnlyList<TranslationGroupRow> Groups, IReadOnlyList<TranslationAdminRow> Entries, string? Culture, string? Category, string? Search, bool MissingOnly, int TotalKeys, int MissingCount);

/// <summary>One row in an Excel translation import preview.</summary>
public sealed record TranslationExcelPreviewItem(string Key, string Culture, string Action, string? Error);
/// <summary>Validated summary of an uploaded translation workbook.</summary>
public sealed record TranslationExcelPreview(int TotalRows, int CreateCount, int UpdateCount, int UnchangedCount, int SkippedCount,
    int InvalidCount, string Sha256, IReadOnlyList<TranslationExcelPreviewItem> Items);

/// <summary>LanguageAdministrationService coordinates the corresponding application functionality.</summary>
public sealed partial class LanguageAdministrationService
{
    private readonly IDbContextFactory<AppDbContext> _factory;
    private readonly IAuditLogger _audit;
    private readonly ILogger<LanguageAdministrationService> _logger;
    private static readonly object CacheLock = new();
    private static Dictionary<string, Dictionary<string, string>> _runtime = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string?> _fallbacks = new(StringComparer.OrdinalIgnoreCase);
    private static Dictionary<string, string> _directions = new(StringComparer.OrdinalIgnoreCase);
    private static IReadOnlyList<LanguageOptionRow> _enabledLanguages = Array.Empty<LanguageOptionRow>();
    private static string _defaultCulture = "ar";
    private static readonly Regex CulturePattern = new(@"^[a-zA-Z]{2,3}(-[a-zA-Z0-9]{2,8})*$", RegexOptions.Compiled);
    private static readonly Regex LiteralLocalizationKeyPattern = new(
        @"(?:Loc\.T|Loc\.Js|Loc\.JsonDict|LocalizationService\.Get)\s*\(\s*[""]([A-Za-z0-9_.-]+)[""](?!\s*\+)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex JsonDictCallPattern = new(
        @"\bLoc\s*\.\s*JsonDict\s*\((?<arguments>[\s\S]*?)\)",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly Regex LiteralJsonKeyPattern = new(
        @"[""]([A-Za-z0-9_.-]+)[""]",
        RegexOptions.Compiled | RegexOptions.CultureInvariant);
    private static readonly string[] DynamicLocalizationPrefixes =
    [
        "Greeting_", "Backup_Collection_", "PlanFeature_", "PlanFeatureDescription_",
        "Platform_Tenant_Status_", "Platform_Subscription_Status_",
        "Platform_Membership_Status_", "Tenant_Role_"
    ];

    public LanguageAdministrationService(IDbContextFactory<AppDbContext> factory, IAuditLogger audit, ILogger<LanguageAdministrationService> logger)
    { _factory = factory; _audit = audit; _logger = logger; }

    /// <summary>Resolves a saved request-culture cookie against the currently enabled language catalog.</summary>
    public static string ResolveEnabledRequestCulture(string? cookieValue)
    {
        lock (CacheLock)
        {
            if (!string.IsNullOrWhiteSpace(cookieValue))
            {
                var parsed = CookieRequestCultureProvider.ParseCookieValue(cookieValue);
                var requestedCulture = parsed?.Cultures.FirstOrDefault().Value;
                if (!string.IsNullOrWhiteSpace(requestedCulture))
                {
                    var enabled = _enabledLanguages.FirstOrDefault(language =>
                        string.Equals(language.CultureCode, requestedCulture, StringComparison.OrdinalIgnoreCase));
                    if (enabled is not null) return enabled.CultureCode;
                }
            }

            return _defaultCulture;
        }
    }

    /// <summary>
    /// Resolves a requested language code against the enabled catalog: the requested
    /// language when enabled, otherwise the default language, otherwise the first
    /// enabled language, otherwise <c>en</c>.
    /// </summary>
    public static string ResolveEnabledCulture(string? requestedCulture)
    {
        lock (CacheLock)
        {
            var value = requestedCulture;
            if (string.IsNullOrWhiteSpace(value) ||
                !_enabledLanguages.Any(language =>
                    string.Equals(language.CultureCode, value, StringComparison.OrdinalIgnoreCase)))
            {
                value = _defaultCulture;
            }

            if (_enabledLanguages.Any(language =>
                string.Equals(language.CultureCode, value, StringComparison.OrdinalIgnoreCase)))
            {
                return value;
            }

            return _enabledLanguages.FirstOrDefault()?.CultureCode ?? "en";
        }
    }

    /// <summary>Reloads the localization runtime configuration.</summary>
    public async Task RefreshRuntimeAsync(CancellationToken ct = default)
    {
        try
        {
            await using var db = await _factory.CreateDbContextAsync(ct);
            var languages = await db.Languages.AsNoTracking().Where(x => x.IsEnabled).ToListAsync(ct);
            var values = await db.TranslationValues.AsNoTracking().Join(db.Languages.AsNoTracking().Where(l => l.IsEnabled), v => v.CultureCode, l => l.CultureCode, (v,l) => v).ToListAsync(ct);
            var cache = languages.ToDictionary(x => x.CultureCode, _ => new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            foreach (var row in values) if (cache.TryGetValue(row.CultureCode, out var map)) map[row.Key] = row.Value;
            lock (CacheLock)
            {
                _runtime = cache;
                _fallbacks = languages.ToDictionary(x => x.CultureCode, x => x.FallbackCulture, StringComparer.OrdinalIgnoreCase);
                _directions = languages.ToDictionary(x => x.CultureCode, x => x.Direction, StringComparer.OrdinalIgnoreCase);
                _enabledLanguages = languages.OrderBy(x => x.SortOrder).ThenBy(x => x.CultureCode)
                    .Select(x => new LanguageOptionRow(x.CultureCode, x.EnglishName, x.NativeName, x.Direction, x.Flag)).ToArray();
                _defaultCulture = languages.FirstOrDefault(x => x.IsDefault)?.CultureCode
                    ?? languages.FirstOrDefault()?.CultureCode ?? "ar";
            }
        }
        catch (Exception ex) { _logger.LogWarning(ex, "Dynamic localization cache refresh failed; resource files remain the fallback."); }
    }

    /// <summary>Extracts complete literal localization keys, including every literal argument passed to JsonDict.</summary>
    internal static IReadOnlyCollection<string> FindLiteralLocalizationKeys(string source)
    {
        if (string.IsNullOrEmpty(source)) return Array.Empty<string>();
        var keys = LiteralLocalizationKeyPattern.Matches(source)
            .Select(match => match.Groups[1].Value)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (Match call in JsonDictCallPattern.Matches(source))
            foreach (Match match in LiteralJsonKeyPattern.Matches(call.Groups["arguments"].Value))
                keys.Add(match.Groups[1].Value);
        return keys.ToArray();
    }

    internal static bool ShouldArchiveVerifiedUnusedKey(
        string key, IReadOnlySet<string> sourceKeys, IReadOnlySet<string> resourceKeys)
    {
        if (string.IsNullOrWhiteSpace(key) || sourceKeys.Contains(key) || resourceKeys.Contains(key))
            return false;
        return !DynamicLocalizationPrefixes.Any(prefix =>
            key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Identifies an accidental database entry containing only a dynamic localization prefix.
    /// Concrete keys such as PlanFeature_audit_logs remain valid and are never archived.
    /// </summary>
    internal static bool IsDynamicLocalizationPrefixPlaceholder(string key) =>
        !string.IsNullOrWhiteSpace(key) &&
        DynamicLocalizationPrefixes.Any(prefix =>
            string.Equals(key, prefix, StringComparison.OrdinalIgnoreCase));

    /// <summary>Preserves usable database translations and repairs invalid values from a verified resource.</summary>
    internal static string? ResolveResourceScanValue(string key, string? storedValue, string? resourceValue)
    {
        if (BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, storedValue))
            return storedValue!.Trim();
        if (BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, resourceValue))
            return resourceValue!.Trim();
        return null;
    }

    /// <summary>Chooses a usable stored translation or a usable compiled resource for the language editor.</summary>
    internal static string ResolveAdminDisplayValue(string key, string? storedValue, string? resourceValue)
    {
        if (BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, storedValue))
            return storedValue!.Trim();
        if (BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, resourceValue))
            return resourceValue!.Trim();

        // Keep an invalid stored value visible only when no safe resource fallback exists,
        // so administrators can still identify and repair the underlying database value.
        return storedValue ?? string.Empty;
    }

    private static async Task<bool> WouldCreateFallbackCycleAsync(AppDbContext db,string culture,string fallback,CancellationToken ct)
    {
        var map=await db.Languages.AsNoTracking().ToDictionaryAsync(x=>x.CultureCode,x=>x.FallbackCulture, StringComparer.OrdinalIgnoreCase,ct);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase){culture}; var current=fallback;
        while(!string.IsNullOrWhiteSpace(current)){ if(!seen.Add(current)) return true; current=map.GetValueOrDefault(current); }
        return false;
    }

    /// <summary>Maps the neutral English resource and culture-specific resource files to their database cultures.</summary>
    internal static string ResolveResourceCultureCode(string resourceName)
    {
        if (string.Equals(resourceName, "Shared", StringComparison.OrdinalIgnoreCase))
            return "en";

        return resourceName.StartsWith("Shared.", StringComparison.OrdinalIgnoreCase)
            ? resourceName["Shared.".Length..]
            : "en";
    }

    /// <summary>Reads a translation workbook without changing stored data.</summary>
    public static IReadOnlyList<TranslationImportRow> ParseTranslationExcel(byte[] bytes)
    {
        if (bytes is null || bytes.Length == 0 || bytes.Length > 5 * 1024 * 1024)
            throw new InvalidDataException("Workbook is empty or exceeds the 5 MB limit.");
        using var input = new MemoryStream(bytes, writable: false);
        using var workbook = new XLWorkbook(input);
        if (!workbook.Worksheets.Contains("Translations"))
            throw new InvalidDataException("The workbook must contain a Translations sheet.");
        var sheet = workbook.Worksheet("Translations");
        var expected = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        for (var column = 1; column <= expected.Length; column++)
        {
            var cell = sheet.Cell(1, column);
            if (cell.HasFormula || !string.Equals(cell.GetString().Trim(), expected[column - 1], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The workbook columns do not match the translation template.");
        }
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? 1;
        if (lastRow < 2 || lastRow > 50001)
            throw new InvalidDataException("The workbook must contain between 1 and 50000 translation rows.");
        var rows = new List<TranslationImportRow>();
        for (var row = 2; row <= lastRow; row++)
        {
            var cells = Enumerable.Range(1, 6).Select(column => sheet.Cell(row, column)).ToArray();
            if (cells.Any(cell => cell.HasFormula))
                throw new InvalidDataException($"Formula cells are not allowed (row {row}).");
            var fields = cells.Select(cell => cell.GetString()).ToArray();
            if (fields.All(string.IsNullOrWhiteSpace)) continue;
            if (fields[0].Length > 200 || fields[1].Length > 100 || fields[2].Length > 160 ||
                fields[3].Length > 500 || fields[4].Length > 16 || fields[5].Length > 4000)
                throw new InvalidDataException($"A field exceeds its allowed length (row {row}).");
            rows.Add(new TranslationImportRow(fields[0], fields[1], fields[2], fields[3], fields[4], fields[5]));
        }
        if (rows.Count == 0 || rows.Count > 50000)
            throw new InvalidDataException("The workbook must contain between 1 and 50000 translation rows.");
        return rows;
    }

    /// <summary>Validates workbook rows and classifies each change without persisting anything.</summary>
    public async Task<TranslationExcelPreview> PreviewExcelImportAsync(
        IReadOnlyCollection<TranslationImportRow> rows, string sha256, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var cultures = await db.Languages.AsNoTracking().Where(x => x.IsEnabled)
            .Select(x => x.CultureCode).ToListAsync(ct);
        var cultureLookup = cultures.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var existing = await db.TranslationValues.AsNoTracking()
            .ToDictionaryAsync(x => (x.Key, x.CultureCode), x => x.Value, ct);
        var seen = new HashSet<(string Key, string Culture)>();
        var items = new List<TranslationExcelPreviewItem>();
        var create = 0; var update = 0; var unchanged = 0; var skipped = 0; var invalid = 0;
        foreach (var row in rows)
        {
            var key = row.Key?.Trim() ?? string.Empty;
            var culture = row.Culture?.Trim() ?? string.Empty;
            string? error = null;
            if (string.IsNullOrWhiteSpace(key) || key.Length > 200 ||
                !Regex.IsMatch(key, @"^[A-Za-z0-9_.-]+$", RegexOptions.CultureInvariant))
                error = "Invalid translation key.";
            else if (!cultureLookup.Contains(culture))
                error = "Culture is not enabled.";
            else if (!seen.Add((key, culture)))
                error = "Duplicate key and culture in workbook.";
            else if ((row.Value?.Trim().Length ?? 0) > 4000 ||
                (!string.IsNullOrWhiteSpace(row.Value) &&
                 !BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key, row.Value.Trim())))
                error = "Translation value is invalid.";
            if (error is not null)
            {
                invalid++;
                items.Add(new(key, culture, "Invalid", error));
                continue;
            }
            if (string.IsNullOrWhiteSpace(row.Value))
            {
                skipped++;
                items.Add(new(key, culture, "Skip", null));
                continue;
            }
            var action = !existing.TryGetValue((key, culture), out var oldValue) ? "Create"
                : string.Equals(oldValue, row.Value.Trim(), StringComparison.Ordinal) ? "Unchanged" : "Update";
            if (action == "Create") create++;
            else if (action == "Update") update++;
            else unchanged++;
            items.Add(new(key, culture, action, null));
        }
        return new(rows.Count, create, update, unchanged, skipped, invalid, sha256,
            items.Take(250).ToArray());
    }

    private static string NormalizeCategory(string? value) => value is "Controllers" or "Services" or "Views" or "Shared" or "JavaScript" or "Validation" or "System" ? value : "System";
}
