using System.Globalization;
using System.Text.RegularExpressions;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Localization;
using ClosedXML.Excel;

namespace BuildingManagementMvc.Services;

/// <summary>Language, translation and import/export mutations.</summary>
public sealed partial class LanguageAdministrationService
{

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

    /// <summary>Creates or updates a localized translation.</summary>
    public async Task<(bool Success,string Message)> SaveTranslationAsync(string key,string category,string sourceGroup,string? description,string culture,string value,string actor,CancellationToken ct)
    {
        key=(key??"").Trim(); culture=(culture??"").Trim();
        // Translations may be rendered as raw HTML: keep only safe formatting markup.
        value=TranslationHtmlSanitizer.Sanitize(value);
        if(string.IsNullOrWhiteSpace(key)||key.Length>200||string.IsNullOrEmpty(value)||value.Length>4000||!BuildingManagementMvc.Loc.IsUsableRuntimeTranslation(key,value)) return (false,BuildingManagementMvc.Loc.T("LanguageAdmin_TranslationInvalid"));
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
            // Imported values may be rendered as raw HTML: keep only safe formatting markup.
            Value = TranslationHtmlSanitizer.Sanitize(row.Value)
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
}
