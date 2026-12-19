using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;


/// <summary>Mobile API endpoints for the Languages area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Languages mobile endpoints (segment 24).</summary>
    private static void MapLanguagesEndpoints24(IEndpointRouteBuilder endpoints, IWebHostEnvironment environment)
    {


endpoints.MapGet("/api/v1/mobile/platform/languages", async (
    string? culture, string? category, string? search, bool missingOnly,
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    await languages.RefreshRuntimeAsync(ct);
    var page = await languages.GetPageAsync(culture, category, search, missingOnly, ct);
    return Results.Ok(new
    {
        page.Culture, page.Category, page.Search, page.MissingOnly, page.TotalKeys, page.MissingCount,
        languages = page.Languages,
        groups = page.Groups,
        translations = page.Entries
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/languages", async (
    MobileLanguageSaveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Culture) || request.Culture.Length > 16 ||
        string.IsNullOrWhiteSpace(request.EnglishName) || request.EnglishName.Length > 80 ||
        string.IsNullOrWhiteSpace(request.NativeName) || request.NativeName.Length > 80 ||
        (request.FallbackCulture?.Length ?? 0) > 16 || (request.Flag?.Length ?? 0) > 32 ||
        request.SortOrder is < 0 or > 10000)
        return Results.BadRequest(new { error = "invalid_language" });
    var result = await languages.SaveLanguageAsync(request.Culture, request.EnglishName,
        request.NativeName, request.Direction, request.FallbackCulture, request.Flag,
        request.Enabled, request.IsDefault, request.SortOrder, actor, ct);
    return result.Success ? Results.Ok(new { result.Message }) : Results.BadRequest(new { result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations", async (
    MobileTranslationSaveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > 200 ||
        string.IsNullOrWhiteSpace(request.Culture) || request.Culture.Length > 16 ||
        (request.Category?.Length ?? 0) > 100 || (request.SourceGroup?.Length ?? 0) > 160 ||
        (request.Description?.Length ?? 0) > 500 || request.Value is null || request.Value.Length > 4000)
        return Results.BadRequest(new { error = "invalid_translation" });
    var result = await languages.SaveTranslationAsync(request.Key, request.Category ?? "Shared",
        request.SourceGroup ?? "Shared", request.Description, request.Culture, request.Value, actor, ct);
    return result.Success ? Results.Ok(new { result.Message }) : Results.BadRequest(new { result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/platform/translations/template.xlsx", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var bytes = await languages.ExportExcelAsync(ct);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "translations-template.xlsx");
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations/import/preview.xlsx", async (
    [FromForm] IFormFile file, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    if (file is null || file.Length is 0 or > 5 * 1024 * 1024)
        return Results.BadRequest(new { error = "invalid_excel_file" });
    try
    {
        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var preview = await languages.PreviewExcelImportAsync(rows, hash, ct);
        return Results.Ok(new { preview.TotalRows, preview.CreateCount, preview.UpdateCount,
            preview.UnchangedCount, preview.SkippedCount, preview.InvalidCount, preview.Sha256, preview.Items });
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.BadRequest(new { error = "invalid_translation_workbook", detail = ex.Message });
    }
}).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/platform/translations/import/confirm.xlsx", async (
    [FromForm] IFormFile file, [FromForm] string expectedSha256, ClaimsPrincipal user,
    MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (file is null || file.Length is 0 or > 5 * 1024 * 1024 ||
        string.IsNullOrWhiteSpace(expectedSha256) || expectedSha256.Length != 64)
        return Results.BadRequest(new { error = "invalid_excel_confirmation" });
    try
    {
        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actualHash),
            Encoding.ASCII.GetBytes(expectedSha256.Trim().ToUpperInvariant())))
            return Results.Conflict(new { error = "workbook_changed_after_preview" });
        var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
        var preview = await languages.PreviewExcelImportAsync(rows, actualHash, ct);
        if (preview.InvalidCount > 0)
            return Results.BadRequest(new { error = "workbook_contains_invalid_rows", preview.InvalidCount, preview.Items });
        var imported = await languages.ImportTranslationsAsync(rows, actor, ct);
        return Results.Ok(new { imported, preview.CreateCount, preview.UpdateCount, preview.UnchangedCount, preview.SkippedCount });
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.BadRequest(new { error = "invalid_translation_workbook", detail = ex.Message });
    }
}).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

endpoints.MapGet("/api/v1/mobile/platform/translations/export.csv", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var csv = await languages.ExportCsvAsync(ct);
    var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
    return Results.File(bytes, "text/csv; charset=utf-8", "translations.csv");
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations/import", async (
    MobileTranslationImportRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (request.Rows is null || request.Rows.Count is 0 or > 2000 ||
        request.Rows.Any(row => row.Key?.Length > 200 || row.Culture?.Length > 16 ||
            row.Category?.Length > 100 || row.SourceGroup?.Length > 160 ||
            row.Description?.Length > 500 || row.Value?.Length > 4000))
        return Results.BadRequest(new { error = "invalid_translation_import" });
    var imported = await languages.ImportTranslationsAsync(request.Rows, actor, ct);
    return Results.Ok(new { imported });
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/platform/translations/scan", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages,
    IWebHostEnvironment environment, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    var discovered = await languages.ScanSourceFilesAsync(environment.ContentRootPath, actor, ct);
    return Results.Ok(new { discovered });
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");
    }
}
