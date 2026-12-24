using System.Globalization;
using System.Text.RegularExpressions;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Localization;
using ClosedXML.Excel;

namespace BuildingManagementMvc.Services;

/// <summary>Language catalog and translation queries.</summary>
public sealed partial class LanguageAdministrationService
{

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
                    catch (CultureNotFoundException) { /* unknown fallback culture: try the next link */ }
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

    /// <summary>Gets the configured default culture.</summary>
    public static string GetDefaultCulture() { lock (CacheLock) return _defaultCulture; }

    /// <summary>Gets the enabled language choices cached by the localization runtime.</summary>
    public static IReadOnlyList<LanguageOptionRow> GetEnabledLanguages()
    {
        lock (CacheLock) return _enabledLanguages.ToArray();
    }

    /// <summary>Gets the text direction for the active culture.</summary>
    public static string GetDirection(string culture) { lock (CacheLock) { if (_directions.TryGetValue(culture,out var direction)) return direction; try { var parent=CultureInfo.GetCultureInfo(culture).Parent.Name; if (_directions.TryGetValue(parent,out direction)) return direction; } catch (CultureNotFoundException) { /* unknown culture: derive direction from the prefix */ } return culture.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "RTL" : "LTR"; } }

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
}
