﻿using System.Security.Claims;
using System.Security.Cryptography;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>LanguageManagementController coordinates the corresponding application controller actions.</summary>
[Authorize(Roles="superadmin")]
[ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
public sealed class LanguageManagementController : Controller
{
    private readonly LanguageAdministrationService _service;
    private readonly IWebHostEnvironment _environment;
    public LanguageManagementController(LanguageAdministrationService service, IWebHostEnvironment environment) { _service=service; _environment=environment; }

    /// <summary>Displays the administration page and its current records.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(string? culture,string? category,string? search,bool missingOnly=false,CancellationToken ct=default)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        await _service.RefreshRuntimeAsync(ct);
        return View(await _service.GetPageAsync(culture,category,search,missingOnly,ct));
    }

    /// <summary>Scans application source files for localization resources.</summary>
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> ScanSources(CancellationToken ct)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        var actor=User.FindFirstValue(ClaimTypes.NameIdentifier); if(string.IsNullOrWhiteSpace(actor)) return Forbid();
        var count=await _service.ScanSourceFilesAsync(_environment.ContentRootPath,actor,ct);
        TempData["Message"]=BuildingManagementMvc.Loc.T("LanguageAdmin_ScanCompleted", count);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Downloads the editable Excel translation workbook.</summary>
    [HttpGet]
    public async Task<IActionResult> ExportExcel(CancellationToken ct)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        var bytes = await _service.ExportExcelAsync(ct);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "translations-template.xlsx");
    }

    /// <summary>Validates an uploaded workbook and displays a non-persisting preview.</summary>
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> PreviewExcel(IFormFile? file, CancellationToken ct)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        if (file is null || file.Length is 0 or > 5 * 1024 * 1024)
        {
            TempData["Error"] = "ملف Excel غير صالح أو أكبر من 5 ميجابايت.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await using var input = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
            var hash = Convert.ToHexString(SHA256.HashData(bytes));
            var preview = await _service.PreviewExcelImportAsync(rows, hash, ct);
            ViewData["UploadFileName"] = Path.GetFileName(file.FileName);
            return View("ImportExcelPreview", preview);
        }
        catch (Exception ex) when (ex is InvalidDataException or ClosedXML.Excel.XLException or FormatException)
        {
            TempData["Error"] = "تعذر قراءة ملف Excel: " + ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    /// <summary>Imports only after the exact workbook shown in preview is uploaded again.</summary>
    [HttpPost, ValidateAntiForgeryToken, RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<IActionResult> ImportExcel(IFormFile? file, string? expectedSha256, CancellationToken ct)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        var actor = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(actor)) return Forbid();
        if (file is null || file.Length is 0 or > 5 * 1024 * 1024 ||
            string.IsNullOrWhiteSpace(expectedSha256))
        {
            TempData["Error"] = "أعد اختيار نفس ملف Excel الذي تمت معاينته.";
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await using var input = file.OpenReadStream();
            using var buffer = new MemoryStream();
            await input.CopyToAsync(buffer, ct);
            var bytes = buffer.ToArray();
            var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
            if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.ASCII.GetBytes(actualHash),
                System.Text.Encoding.ASCII.GetBytes(expectedSha256.Trim().ToUpperInvariant())))
            {
                TempData["Error"] = "الملف مختلف عن الملف الذي تمت معاينته. ابدأ المعاينة من جديد.";
                return RedirectToAction(nameof(Index));
            }
            var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
            var preview = await _service.PreviewExcelImportAsync(rows, actualHash, ct);
            if (preview.InvalidCount > 0)
            {
                ViewData["UploadFileName"] = Path.GetFileName(file.FileName);
                return View("ImportExcelPreview", preview);
            }
            var imported = await _service.ImportTranslationsAsync(rows, actor, ct);
            TempData["Message"] = $"تم استيراد {imported} ترجمة من ملف Excel.";
            return RedirectToAction(nameof(Index));
        }
        catch (Exception ex) when (ex is InvalidDataException or ClosedXML.Excel.XLException or FormatException)
        {
            TempData["Error"] = "تعذر استيراد ملف Excel: " + ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    /// <summary>Exports localization data as a CSV file.</summary>
    [HttpGet]
    public async Task<IActionResult> ExportCsv(CancellationToken ct)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        var csv=await _service.ExportCsvAsync(ct);
        return File(System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(csv)).ToArray(),"text/csv; charset=utf-8","translations.csv");
    }

    /// <summary>Imports localization data from a CSV file.</summary>
    [HttpPost,ValidateAntiForgeryToken,RequestSizeLimit(5*1024*1024)]
    public async Task<IActionResult> ImportCsv(IFormFile? file,CancellationToken ct)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        var actor=User.FindFirstValue(ClaimTypes.NameIdentifier); if(string.IsNullOrWhiteSpace(actor)) return Forbid();
        if(file==null||file.Length==0||file.Length>5*1024*1024){TempData["Error"]=BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidCsv");return RedirectToAction(nameof(Index));}

        using var reader=new StreamReader(file.OpenReadStream(),System.Text.Encoding.UTF8,true);
        List<List<string>> parsed;
        try { parsed = ParseCsv(await reader.ReadToEndAsync(ct)); }
        catch (FormatException)
        {
            TempData["Error"]=BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidCsv");
            return RedirectToAction(nameof(Index));
        }

        var expectedHeader = new[] { "Key", "Category", "SourceGroup", "Description", "Culture", "Value" };
        if (parsed.Count < 2 || parsed[0].Count != expectedHeader.Length
            || !parsed[0].SequenceEqual(expectedHeader, StringComparer.OrdinalIgnoreCase))
        {
            TempData["Error"]=BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidCsv");
            return RedirectToAction(nameof(Index));
        }

        var rows=new List<TranslationImportRow>();
        foreach (var fields in parsed.Skip(1))
        {
            if (fields.All(string.IsNullOrWhiteSpace)) continue;
            if (fields.Count != 6)
            {
                TempData["Error"]=BuildingManagementMvc.Loc.T("LanguageAdmin_InvalidCsv");
                return RedirectToAction(nameof(Index));
            }
            rows.Add(new TranslationImportRow(
                RestoreCsvCell(fields[0]), RestoreCsvCell(fields[1]), RestoreCsvCell(fields[2]),
                RestoreCsvCell(fields[3]), RestoreCsvCell(fields[4]), RestoreCsvCell(fields[5])));
        }

        var count=await _service.ImportTranslationsAsync(rows,actor,ct);
        TempData["Message"]=BuildingManagementMvc.Loc.T("LanguageAdmin_ImportCompleted", count);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Reverses the formula-safety prefix added by CsvExportSafety.Cell during export.</summary>
    internal static string RestoreCsvCell(string value)
    {
        if (value.Length < 2 || value[0] != '\'') return value;
        var first = value[1];
        var firstCategory = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(first);
        if (char.IsControl(first) || firstCategory == System.Globalization.UnicodeCategory.Format)
            return value[1..];

        var index = 1;
        while (index < value.Length)
        {
            var character = value[index];
            var category = System.Globalization.CharUnicodeInfo.GetUnicodeCategory(character);
            if (!char.IsWhiteSpace(character) && !char.IsControl(character)
                && category != System.Globalization.UnicodeCategory.Format) break;
            index++;
        }
        return index < value.Length && "=+-@".Contains(value[index]) ? value[1..] : value;
    }

    /// <summary>Parses RFC-style quoted CSV fields, including commas and newlines inside quoted values.</summary>
    internal static List<List<string>> ParseCsv(string csv)
    {
        var rows = new List<List<string>>();
        var fields = new List<string>();
        var field = new System.Text.StringBuilder();
        var quoted = false;

        for (var i = 0; i < csv.Length; i++)
        {
            var ch = csv[i];
            if (quoted)
            {
                if (ch == '"')
                {
                    if (i + 1 < csv.Length && csv[i + 1] == '"') { field.Append('"'); i++; }
                    else quoted = false;
                }
                else field.Append(ch);
                continue;
            }

            if (ch == '"' && field.Length == 0) { quoted = true; continue; }
            if (ch == ',') { fields.Add(field.ToString()); field.Clear(); continue; }
            if (ch == '\r' || ch == '\n')
            {
                fields.Add(field.ToString());
                field.Clear();
                if (fields.Any(value => value.Length > 0)) rows.Add(fields);
                fields = new List<string>();
                if (ch == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                continue;
            }
            field.Append(ch);
        }

        if (quoted) throw new FormatException("CSV contains an unclosed quoted field.");
        if (field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            if (fields.Any(value => value.Length > 0)) rows.Add(fields);
        }
        return rows;
    }

    /// <summary>Creates or updates a language definition.</summary>
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveLanguage(string culture,string englishName,string nativeName,string direction,string? fallback,string? flag,bool enabled,bool isDefault,int sortOrder,CancellationToken ct)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        var actor=User.FindFirstValue(ClaimTypes.NameIdentifier); if(string.IsNullOrWhiteSpace(actor)) return Forbid();
        var result=await _service.SaveLanguageAsync(culture,englishName,nativeName,direction,fallback,flag,enabled,isDefault,sortOrder,actor,ct);
        TempData[result.Success?"Message":"Error"]=result.Message; return RedirectToAction(nameof(Index),new{culture});
    }

    /// <summary>Creates or updates a translation entry.</summary>
    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTranslation(string key,string category,string sourceGroup,string? description,string culture,string value,CancellationToken ct)
    {
        if(User.HasClaim("impersonated","true")) return Forbid();
        var actor=User.FindFirstValue(ClaimTypes.NameIdentifier); if(string.IsNullOrWhiteSpace(actor)) return Forbid();
        var result=await _service.SaveTranslationAsync(key,category,sourceGroup,description,culture,value,actor,ct);
        TempData[result.Success?"Message":"Error"]=result.Message; return RedirectToAction(nameof(Index),new{culture,category,search=key});
    }
}
