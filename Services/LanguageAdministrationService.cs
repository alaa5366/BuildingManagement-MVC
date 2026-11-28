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
public sealed class LanguageAdministrationService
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

    /// <summary>Gets the active localization runtime configuration.</summary>
    public static string? GetRuntime(string key, string culture)
    {
        lock (CacheLock)
        {
            var current = culture;
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (!string.IsNullOrWhiteSpace(current) && visited.Add(current))
            {
                if (_runtime.TryGetValue(current, out var values) && values.TryGetValue(key, out var value)) return value;
                string parent;
                try { parent = CultureInfo.GetCultureInfo(current).Parent.Name; }
                catch (CultureNotFoundException) { break; }
                if (string.IsNullOrWhiteSpace(parent) || visited.Contains(parent)) break;
                current = parent;
            }
            return null;
        }
    }

    /// <summary>Gets a configured fallback translation after culture-specific resources have been checked.</summary>
    public static string? GetFallbackRuntime(string key, string culture)
    {
        lock (CacheLock)
        {
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var cultureToCheck = culture;
            while (!string.IsNullOrWhiteSpace(cultureToCheck) && visited.Add(cultureToCheck))
            {
                var fallback = _fallbacks.GetValueOrDefault(cultureToCheck);
                while (!string.IsNullOrWhiteSpace(fallback) && visited.Add(fallback))
                {
                    if (_runtime.TryGetValue(fallback, out var values) && values.TryGetValue(key, out var value)) return value;
                    try
                    {
                        var parent = CultureInfo.GetCultureInfo(fallback).Parent.Name;
                        if (!string.IsNullOrWhiteSpace(parent) && !visited.Contains(parent)) { fallback = parent; continue; }
                    }
                    catch (CultureNotFoundException) { }
                    fallback = _fallbacks.GetValueOrDefault(fallback);
                }
                try { cultureToCheck = CultureInfo.GetCultureInfo(cultureToCheck).Parent.Name; }
                catch (CultureNotFoundException) { cultureToCheck = string.Empty; }
            }
            return null;
        }
    }

    /// <summary>Gets a value from the configured default culture as the final fallback.</summary>
    public static string? GetDefaultRuntime(string key)
    {
        lock (CacheLock)
            return _runtime.TryGetValue(_defaultCulture, out var defaults) && defaults.TryGetValue(key, out var value) ? value : null;
    }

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

    /// <summary>Gets the configured default culture.</summary>
    public static string GetDefaultCulture() { lock (CacheLock) return _defaultCulture; }

    /// <summary>Gets the enabled language choices cached by the localization runtime.</summary>
    public static IReadOnlyList<LanguageOptionRow> GetEnabledLanguages()
    {
        lock (CacheLock) return _enabledLanguages.ToArray();
    }

    /// <summary>Gets the text direction for the active culture.</summary>
    public static string GetDirection(string culture) { lock (CacheLock) { if (_directions.TryGetValue(culture,out var direction)) return direction; try { var parent=CultureInfo.GetCultureInfo(culture).Parent.Name; if (_directions.TryGetValue(parent,out direction)) return direction; } catch (CultureNotFoundException) { } return culture.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "RTL" : "LTR"; } }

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

    /// <summary>Retrieves a paginated view of localization languages or translations.</summary>
    public async Task<LanguageAdminPage> GetPageAsync(string? culture, string? category, string? search, bool missingOnly, CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var languages = await db.Languages.AsNoTracking().OrderBy(x => x.SortOrder).ThenBy(x => x.CultureCode)
            .Select(x => new LanguageAdminRow(x.CultureCode,x.EnglishName,x.NativeName,x.Direction,x.FallbackCulture,x.Flag,x.IsEnabled,x.IsDefault,x.SortOrder)).ToListAsync(ct);
        var selected = languages.FirstOrDefault(x => x.IsEnabled && string.Equals(x.CultureCode, culture, StringComparison.OrdinalIgnoreCase))?.CultureCode
            ?? languages.FirstOrDefault(x => x.IsEnabled && x.IsDefault)?.CultureCode
            ?? languages.FirstOrDefault(x => x.IsEnabled)?.CultureCode
            ?? "ar";
        var query = db.TranslationEntries.AsNoTracking().Where(x => !x.IsArchived);
        if (!string.IsNullOrWhiteSpace(category)) query = query.Where(x => x.Category == category);
        if (!string.IsNullOrWhiteSpace(search)) query = query.Where(x => x.Key.Contains(search) || x.SourceGroup.Contains(search) || (x.Description != null && x.Description.Contains(search)));

        var entries = await query.OrderBy(x => x.Category).ThenBy(x => x.SourceGroup).ThenBy(x => x.Key).ToListAsync(ct);
        var totalKeys = entries.Count;
        var translations = await (from value in db.TranslationValues.AsNoTracking()
                                   join entry in query on value.Key equals entry.Key
                                   select value).ToListAsync(ct);
        var valueMap = translations.ToDictionary(x => (x.Key, x.CultureCode), x => x.Value);

        var rows = entries.Select(entry =>
        {
            valueMap.TryGetValue((entry.Key, selected), out var storedValue);
            var exactResourceValue = BuildingManagementMvc.Loc.GetExactCultureResourceValue(entry.Key, selected);
            var isInvalid = storedValue is not null && !BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, storedValue);
            var isMissing = !BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, storedValue)
                && !BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, exactResourceValue);
            var displayValue = ResolveAdminDisplayValue(entry.Key, storedValue, exactResourceValue);
            var translatedLanguages = languages.Count(language => language.IsEnabled &&
                ((valueMap.TryGetValue((entry.Key, language.CultureCode), out var languageValue)
                    && BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, languageValue))
                 || BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key,
                    BuildingManagementMvc.Loc.GetExactCultureResourceValue(entry.Key, language.CultureCode))));
            return new TranslationAdminRow(entry.Key, entry.Category, entry.SourceGroup, entry.Description,
                displayValue, isMissing, isInvalid, translatedLanguages);
        }).ToList();

        var missingCount = rows.Count(x => x.IsMissing || x.IsInvalid);
        if (missingOnly) rows = rows.Where(x => x.IsMissing || x.IsInvalid).ToList();
        var groups = rows.GroupBy(x => new { x.Category, x.SourceGroup })
            .Select(g => new TranslationGroupRow(g.Key.Category, g.Key.SourceGroup, g.Count(), g.Count(x => x.IsMissing || x.IsInvalid)))
            .ToList();
        return new(languages, groups, rows, selected, category, search, missingOnly, totalKeys, missingCount);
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

    /// <summary>Creates or updates a localization language.</summary>
    public async Task<(bool Success,string Message)> SaveLanguageAsync(string culture,string englishName,string nativeName,string direction,string? fallback,string? flag,bool enabled,bool isDefault,int sortOrder,string actor,CancellationToken ct)
    {
        culture = (culture ?? "").Trim();
        if (!CulturePattern.IsMatch(culture) || !CultureInfo.GetCultures(CultureTypes.AllCultures).Any(x => x.Name.Equals(culture,StringComparison.OrdinalIgnoreCase)))
            return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidCulture"));
        if (string.IsNullOrWhiteSpace(englishName) || string.IsNullOrWhiteSpace(nativeName) || (direction!="RTL" && direction!="LTR"))
            return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidLanguageDetails"));
        if (!string.IsNullOrWhiteSpace(fallback) && (!CulturePattern.IsMatch(fallback) || fallback.Equals(culture,StringComparison.OrdinalIgnoreCase)))
            return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidFallback"));
        await using var db = await _factory.CreateDbContextAsync(ct);
        if (isDefault && !enabled) return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_DefaultDisabled"));
        if (!string.IsNullOrWhiteSpace(fallback) &&
            !await db.Languages.AnyAsync(x => x.CultureCode == fallback.Trim() && x.IsEnabled, ct))
            return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_FallbackUnavailable"));
        var entity = await db.Languages.FindAsync([culture],ct);
        if (entity == null) { entity = new LanguageEntity { CultureCode=culture }; db.Languages.Add(entity); }
        entity.EnglishName=englishName.Trim(); entity.NativeName=nativeName.Trim(); entity.Direction=direction;
        entity.FallbackCulture=string.IsNullOrWhiteSpace(fallback)?null:fallback.Trim(); entity.Flag=string.IsNullOrWhiteSpace(flag)?null:flag.Trim();
        entity.IsEnabled=enabled; entity.SortOrder=Math.Clamp(sortOrder,0,10000); entity.UpdatedAtUtc=DateTime.UtcNow; entity.UpdatedBy=actor;
        if (isDefault)
        {
            foreach (var item in await db.Languages.Where(x => x.IsDefault && x.CultureCode != culture).ToListAsync(ct)) item.IsDefault = false;
            entity.IsDefault = true;
        }
        else if (entity.IsDefault)
        {
            var hasAlternativeDefault = await db.Languages.AnyAsync(x => x.CultureCode != culture && x.IsDefault && x.IsEnabled, ct);
            if (!hasAlternativeDefault) return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_DefaultReplacementRequired"));
            entity.IsDefault = false;
        }
        if (!string.IsNullOrWhiteSpace(entity.FallbackCulture) && await WouldCreateFallbackCycleAsync(db,culture,entity.FallbackCulture,ct))
            return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_FallbackCycle"));
        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("Language.Configuration.Updated",userId:actor,userRole:"superadmin",metadata:new { culture, enabled, isDefault, direction });
        await RefreshRuntimeAsync(ct);
        return (true,BuildingManagementMvc.Loc.T("LanguageAdmin_LanguageSaved"));
    }

    private static async Task<bool> WouldCreateFallbackCycleAsync(AppDbContext db,string culture,string fallback,CancellationToken ct)
    {
        var map=await db.Languages.AsNoTracking().ToDictionaryAsync(x=>x.CultureCode,x=>x.FallbackCulture, StringComparer.OrdinalIgnoreCase,ct);
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase){culture}; var current=fallback;
        while(!string.IsNullOrWhiteSpace(current)){ if(!seen.Add(current)) return true; current=map.GetValueOrDefault(current); }
        return false;
    }

    /// <summary>Creates or updates a localized translation.</summary>
    public async Task<(bool Success,string Message)> SaveTranslationAsync(string key,string category,string sourceGroup,string? description,string culture,string value,string actor,CancellationToken ct)
    {
        key=(key??"").Trim(); culture=(culture??"").Trim();
        if(string.IsNullOrWhiteSpace(key)||key.Length>200||value is null||value.Length>4000||!BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key,value)) return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_TranslationInvalid"));
        await using var db=await _factory.CreateDbContextAsync(ct);
        var language=await db.Languages.FirstOrDefaultAsync(x=>x.CultureCode==culture&&x.IsEnabled,ct);
        if(language==null) return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_LanguageNotEnabled"));
        var entry=await db.TranslationEntries.FindAsync([key],ct);
        if(entry==null){entry=new TranslationEntryEntity{Key=key};db.TranslationEntries.Add(entry);}
        entry.Category=NormalizeCategory(category);entry.SourceGroup=string.IsNullOrWhiteSpace(sourceGroup)?"Shared":sourceGroup.Trim()[..Math.Min(160,sourceGroup.Trim().Length)];
        entry.Description=string.IsNullOrWhiteSpace(description)?null:description.Trim()[..Math.Min(500,description.Trim().Length)];
        entry.UpdatedAtUtc=DateTime.UtcNow;entry.UpdatedBy=actor;entry.IsArchived=false;
        var translation=await db.TranslationValues.FindAsync([key,culture],ct);
        if(translation==null){translation=new TranslationValueEntity{Key=key,CultureCode=culture};db.TranslationValues.Add(translation);}
        translation.Value=value.Trim();translation.UpdatedAtUtc=DateTime.UtcNow;translation.UpdatedBy=actor;
        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("Language.Translation.Updated",userId:actor,userRole:"superadmin",metadata:new { key,culture,category=entry.Category,sourceGroup=entry.SourceGroup });
        await RefreshRuntimeAsync(ct);
        return (true,BuildingManagementMvc.Loc.T("LanguageAdmin_TranslationSaved"));
    }

    /// <summary>Scans application source files for localization keys.</summary>
    public async Task<int> ScanSourceFilesAsync(string contentRoot, string actor, CancellationToken ct)
    {
        var root = Path.GetFullPath(contentRoot);
        var folders = new[] { ("","System"),("Controllers","Controllers"),("Services","Services"),("Views","Views"),("Models","System"),("ViewModels","System"),("Data","System"),("Attributes","System"),(Path.Combine("wwwroot","js"),"JavaScript") };
        var discovered = new Dictionary<string,(string Category,string Group)>(StringComparer.OrdinalIgnoreCase);
        // A literal immediately followed by '+' is only a dynamic-key prefix,
        // not a complete translation key. Resource scanning below discovers the
        // concrete keys declared by the resource files.
        foreach (var (folder, category) in folders)
        {
            var path = Path.Combine(root, folder);
            if (!Directory.Exists(path)) continue;
            var searchOption = string.IsNullOrEmpty(folder) ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories;
            foreach (var file in Directory.EnumerateFiles(path, category=="Views"?"*.cshtml":category=="JavaScript"?"*.js":"*.cs", searchOption))
            {
                ct.ThrowIfCancellationRequested();
                var group = Path.GetRelativePath(path,file).Replace('\\','/');
                if (group.Length > 160) group = group[^160..];
                string source;
                try { source = await File.ReadAllTextAsync(file,ct); } catch (IOException) { continue; }
                foreach (var key in FindLiteralLocalizationKeys(source))
                    discovered.TryAdd(key,(category,group));
            }
        }

        await using var db = await _factory.CreateDbContextAsync(ct);
        var existing = await db.TranslationEntries.ToDictionaryAsync(x=>x.Key,StringComparer.OrdinalIgnoreCase,ct);
        foreach (var item in discovered)
        {
            if (existing.TryGetValue(item.Key,out var row))
            {
                row.Category=item.Value.Category; row.SourceGroup=item.Value.Group; row.IsArchived=false;
            }
            else { var created = new TranslationEntryEntity { Key=item.Key, Category=item.Value.Category, SourceGroup=item.Value.Group, UpdatedAtUtc=DateTime.UtcNow, UpdatedBy=actor }; db.TranslationEntries.Add(created); existing[item.Key] = created; }
        }

        var resources = Path.Combine(root,"Resources");
        var resourceKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(resources))
        {
            foreach (var file in Directory.EnumerateFiles(resources,"Shared*.resx",SearchOption.TopDirectoryOnly)
                .OrderBy(file => string.Equals(Path.GetFileNameWithoutExtension(file), "Shared", StringComparison.OrdinalIgnoreCase) ? 1 : 0)
                .ThenBy(file => file, StringComparer.OrdinalIgnoreCase))
            {
                var name=Path.GetFileNameWithoutExtension(file);
                var culture=ResolveResourceCultureCode(name);
                var document=System.Xml.Linq.XDocument.Load(file);
                var cultureEnabled = await db.Languages.AnyAsync(x=>x.CultureCode==culture&&x.IsEnabled,ct);
                foreach (var data in document.Root?.Elements("data") ?? [])
                {
                    var key=(string?)data.Attribute("name");
                    var value=(string?)data.Element("value");
                    if (string.IsNullOrWhiteSpace(key) || key.Length>200) continue;
                    // Resource definitions remain discoverable even while a language is disabled.
                    resourceKeys.Add(key);
                    if (!cultureEnabled || string.IsNullOrWhiteSpace(value) || value.Length>4000
                        || !BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key,value)) continue;
                    if (!existing.ContainsKey(key)) { var entry = new TranslationEntryEntity{Key=key,Category="Shared",SourceGroup="Resources/"+Path.GetFileName(file),UpdatedAtUtc=DateTime.UtcNow,UpdatedBy=actor}; db.TranslationEntries.Add(entry); existing[key]=entry; }
                    else existing[key].IsArchived=false;
                    var translation=await db.TranslationValues.FindAsync([key,culture],ct);
                    var resolvedValue=ResolveResourceScanValue(key,translation?.Value,value);
                    if (resolvedValue==null) continue;
                    if (translation==null)
                        db.TranslationValues.Add(new TranslationValueEntity{Key=key,CultureCode=culture,Value=resolvedValue,UpdatedAtUtc=DateTime.UtcNow,UpdatedBy=actor});
                    else if (!string.Equals(translation.Value,resolvedValue,StringComparison.Ordinal))
                    {
                        // Repair only missing/corrupted database values from a verified resource.
                        // Preserve every usable manually maintained translation.
                        translation.Value=resolvedValue;
                        translation.UpdatedAtUtc=DateTime.UtcNow;
                        translation.UpdatedBy=actor;
                    }
                }
            }
        }

        // This manifest contains only keys proven absent from application source and
        // every runtime resource. Archive them instead of letting stale DB rows remain
        // visible as permanently missing translations.
        var verifiedUnusedPath = Path.Combine(resources, "VerifiedUnusedLocalizationKeys.txt");
        if (File.Exists(verifiedUnusedPath))
        {
            var sourceKeys = new HashSet<string>(discovered.Keys, StringComparer.OrdinalIgnoreCase);
            var verifiedUnusedKeys = await File.ReadAllLinesAsync(verifiedUnusedPath, ct);
            foreach (var key in verifiedUnusedKeys.Select(value => value.Trim()).Where(value => value.Length > 0))
            {
                if (!ShouldArchiveVerifiedUnusedKey(key, sourceKeys, resourceKeys)) continue;
                if (existing.TryGetValue(key, out var staleEntry))
                {
                    staleEntry.IsArchived = true;
                    staleEntry.UpdatedAtUtc = DateTime.UtcNow;
                    staleEntry.UpdatedBy = actor;
                }
            }
        }

        // Earlier scanner versions persisted the literal left-hand side of dynamic
        // lookups (for example "PlanFeature_") as if it were a complete key.
        // Archive only exact prefix placeholders; keep all concrete keys and values.
        foreach (var stalePrefixEntry in existing.Values.Where(entry =>
            !entry.IsArchived && IsDynamicLocalizationPrefixPlaceholder(entry.Key)))
        {
            stalePrefixEntry.IsArchived = true;
            stalePrefixEntry.UpdatedAtUtc = DateTime.UtcNow;
            stalePrefixEntry.UpdatedBy = actor;
        }

        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("Language.SourceScan.Completed",userId:actor,userRole:"superadmin",metadata:new { discovered=discovered.Count, root });
        await RefreshRuntimeAsync(ct);
        return discovered.Count;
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
    /// <summary>Builds a complete Excel workbook containing every active key and enabled culture.</summary>
    public async Task<byte[]> ExportExcelAsync(CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var entries = await db.TranslationEntries.AsNoTracking().Where(x => !x.IsArchived)
            .OrderBy(x => x.Category).ThenBy(x => x.SourceGroup).ThenBy(x => x.Key).ToListAsync(ct);
        var languages = await db.Languages.AsNoTracking().Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.CultureCode).ToListAsync(ct);
        var values = await db.TranslationValues.AsNoTracking().ToListAsync(ct);
        var map = values.ToDictionary(x => (x.Key, x.CultureCode), x => x.Value);
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Translations");
        var headers = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        for (var i = 0; i < headers.Length; i++) sheet.Cell(1, i + 1).Value = headers[i];
        var row = 2;
        foreach (var entry in entries)
        foreach (var language in languages)
        {
            map.TryGetValue((entry.Key, language.CultureCode), out var stored);
            var value = BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, stored)
                ? stored!.Trim()
                : BuildingManagementMvc.Loc.GetExactCultureResourceValue(entry.Key, language.CultureCode) ?? string.Empty;
            sheet.Cell(row, 1).Value = entry.Key;
            sheet.Cell(row, 2).Value = entry.Category;
            sheet.Cell(row, 3).Value = entry.SourceGroup;
            sheet.Cell(row, 4).Value = entry.Description ?? string.Empty;
            sheet.Cell(row, 5).Value = language.CultureCode;
            sheet.Cell(row, 6).Value = value;
            row++;
        }
        var header = sheet.Range(1, 1, 1, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.LightBlue;
        sheet.SheetView.FreezeRows(1);
        sheet.RangeUsed()?.SetAutoFilter();
        sheet.Columns(1, 6).AdjustToContents(12, 60);
        sheet.Column(6).Width = 55;
        sheet.Column(6).Style.Alignment.WrapText = true;
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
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

    /// <summary>Exports localization translations as a CSV file.</summary>
    public async Task<string> ExportCsvAsync(CancellationToken ct)
    {
        await using var db = await _factory.CreateDbContextAsync(ct);
        var entries = await db.TranslationEntries.AsNoTracking().Where(x => !x.IsArchived)
            .OrderBy(x => x.Category).ThenBy(x => x.SourceGroup).ThenBy(x => x.Key).ToListAsync(ct);
        var languages = await db.Languages.AsNoTracking().Where(x => x.IsEnabled)
            .OrderBy(x => x.SortOrder).ThenBy(x => x.CultureCode).ToListAsync(ct);
        var translations = await (from value in db.TranslationValues.AsNoTracking()
                                   join entry in db.TranslationEntries.AsNoTracking().Where(x => !x.IsArchived)
                                       on value.Key equals entry.Key
                                   select value).ToListAsync(ct);
        var valueMap = translations.ToDictionary(x => (x.Key, x.CultureCode), x => x.Value);
        var lines = new List<string> { "Key,Category,SourceGroup,Description,Culture,Value" };
        foreach (var entry in entries)
        {
            foreach (var language in languages)
            {
                valueMap.TryGetValue((entry.Key, language.CultureCode), out var storedValue);
                // Never export a corrupted database value when a verified resource
                // translation exists for this culture.
                var value = BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(entry.Key, storedValue)
                    ? storedValue!.Trim()
                    : BuildingManagementMvc.Loc.GetExactCultureResourceValue(entry.Key, language.CultureCode) ?? string.Empty;
                lines.Add(string.Join(",", CsvExportSafety.Cell(entry.Key), CsvExportSafety.Cell(entry.Category),
                    CsvExportSafety.Cell(entry.SourceGroup), CsvExportSafety.Cell(entry.Description),
                    CsvExportSafety.Cell(language.CultureCode), CsvExportSafety.Cell(value)));
            }
        }
        return string.Join("\r\n", lines);
    }

    /// <summary>Imports translations from a CSV file.</summary>
    public async Task<int> ImportTranslationsAsync(IReadOnlyCollection<TranslationImportRow> rows,string actor,CancellationToken ct)
    {
        var normalized = rows.Select(row => row with
        {
            Key = row.Key?.Trim() ?? string.Empty,
            Culture = row.Culture?.Trim() ?? string.Empty,
            Value = row.Value?.Trim() ?? string.Empty
        }).ToList();
        var valid = normalized.Where(x => !string.IsNullOrWhiteSpace(x.Key) && x.Key.Length <= 200
            && x.Value.Length > 0 && x.Value.Length <= 4000
            && BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(x.Key, x.Value)).ToList();
        if (valid.Count == 0) return 0;

        await using var db = await _factory.CreateDbContextAsync(ct);
        var cultures = await db.Languages.AsNoTracking().Where(x => x.IsEnabled)
            .Select(x => x.CultureCode).ToListAsync(ct);
        var cultureLookup = cultures.ToDictionary(x => x, x => x, StringComparer.OrdinalIgnoreCase);
        valid = valid.Where(x => cultureLookup.ContainsKey(x.Culture))
            .Select(x => x with { Culture = cultureLookup[x.Culture] }).ToList();
        if (valid.Count == 0) return 0;

        var keys = valid.Select(x => x.Key).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var existingEntries = new Dictionary<string, TranslationEntryEntity>(StringComparer.OrdinalIgnoreCase);
        var valueMap = new Dictionary<(string Key, string Culture), TranslationValueEntity>();
        // Keep every SQL IN list below SQL Server's 2,100-parameter limit.
        foreach (var keyBatch in keys.Chunk(500))
        {
            var entryBatch = await db.TranslationEntries.Where(x => keyBatch.Contains(x.Key)).ToListAsync(ct);
            foreach (var entry in entryBatch) existingEntries[entry.Key] = entry;
            var valueBatch = await db.TranslationValues.Where(x => keyBatch.Contains(x.Key)).ToListAsync(ct);
            foreach (var value in valueBatch) valueMap[(value.Key, value.CultureCode)] = value;
        }

        foreach (var row in valid)
        {
            if (!existingEntries.TryGetValue(row.Key, out var entry))
            {
                entry = new TranslationEntryEntity { Key = row.Key };
                db.TranslationEntries.Add(entry);
                existingEntries[row.Key] = entry;
            }
            entry.Category = NormalizeCategory(row.Category);
            entry.SourceGroup = string.IsNullOrWhiteSpace(row.SourceGroup) ? "Shared" : row.SourceGroup.Trim()[..Math.Min(160, row.SourceGroup.Trim().Length)];
            entry.Description = string.IsNullOrWhiteSpace(row.Description) ? null : row.Description.Trim()[..Math.Min(500, row.Description.Trim().Length)];
            entry.IsArchived = false;
            entry.UpdatedAtUtc = DateTime.UtcNow;
            entry.UpdatedBy = actor;

            var valueKey = (entry.Key, row.Culture);
            if (!valueMap.TryGetValue(valueKey, out var translation))
            {
                translation = new TranslationValueEntity { Key = entry.Key, CultureCode = row.Culture };
                db.TranslationValues.Add(translation);
                valueMap[valueKey] = translation;
            }
            translation.Value = row.Value;
            translation.UpdatedAtUtc = DateTime.UtcNow;
            translation.UpdatedBy = actor;
        }

        await db.SaveChangesAsync(ct);
        await _audit.LogAsync("Language.Translation.Imported", userId: actor, userRole: "superadmin", metadata: new { count = valid.Count });
        await RefreshRuntimeAsync(ct);
        return valid.Count;
    }

    private static string NormalizeCategory(string? value) => value is "Controllers" or "Services" or "Views" or "Shared" or "JavaScript" or "Validation" or "System" ? value : "System";
}
