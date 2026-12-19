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


/// <summary>Mobile API endpoints for the Backups area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Backups mobile endpoints (segment 27).</summary>
    private static void MapBackupsEndpoints27(IEndpointRouteBuilder endpoints)
    {

        // Backup administration is a platform-level operation, matching the MVC BackupController.
        endpoints.MapGet("/api/v1/mobile/platform/backups", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] BackupService backup,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.ViewBackups, ct))
                return Results.Forbid();

            var stats = await backup.GetStatsAsync();
            var files = scheduled.ListBackupFiles(env).Select(item => new
            {
                fileName = item.FileName, fileSize = item.FileSize, createdAtUtc = item.CreatedAt
            }).ToArray();
            var history = await scheduled.GetHistoryAsync(env, 100);
            var settings = await scheduled.GetSettingsAsync();
            var collections = BackupService.GetKnownCollections().Select(item => new
            {
                name = item.Key, label = item.Value
            }).ToArray();
            return Results.Ok(new { collections, stats, files, history, schedule = settings });
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/create", async (
            MobileBackupCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (request.Collections is null || request.Collections.Count == 0 ||
                request.Collections.Count > BackupService.GetKnownCollections().Count ||
                request.Collections.Distinct(StringComparer.Ordinal).Count() != request.Collections.Count ||
                request.Collections.Any(name => !BackupService.GetKnownCollections().ContainsKey(name)))
                return Results.BadRequest(new { error = "invalid_backup_collections" });

            var (bytes, result) = await backup.CreateBackupAsync(request.Collections, actor);
            if (!result.Success) return Results.Problem(
                title: "Backup creation failed", detail: "The backup was incomplete; no file was returned.",
                statusCode: StatusCodes.Status500InternalServerError);
            return Results.File(bytes, "application/zip", result.FileName ?? "building-management-backup.zip");
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/restore/preview", async (
            IFormFile backupFile, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.RestoreBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (backupFile is null || backupFile.Length is <= 0 or > 100L * 1024 * 1024 ||
                !string.Equals(Path.GetExtension(backupFile.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "invalid_backup_file" });

            await using var stream = backupFile.OpenReadStream();
            var preview = await backup.PreviewRestoreAsync(stream, backupFile.FileName, actor);
            if (!preview.Success) return Results.BadRequest(new { error = "backup_validation_failed", errors = preview.Errors });
            return Results.Ok(new
            {
                preview.Success, preview.FileName, preview.FileSize, preview.RestoreSessionId,
                collections = preview.Collections.Select(item => new
                {
                    item.Collection, item.LabelAr, item.DocCount, item.SizeBytes, item.Selected
                }),
                preview.Errors
            });
        }).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

        endpoints.MapPost("/api/v1/mobile/platform/backups/restore/execute", async (
            MobileBackupRestoreRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.RestoreBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.RestoreSessionId) || request.RestoreSessionId.Length > 64 ||
                request.Collections is null || request.Collections.Count == 0 ||
                request.Collections.Count > BackupService.GetKnownCollections().Count ||
                request.Collections.Distinct(StringComparer.Ordinal).Count() != request.Collections.Count)
                return Results.BadRequest(new { error = "invalid_restore_request" });

            var result = await backup.RestoreSessionAsync(request.RestoreSessionId,
                request.Collections, request.Overwrite, actor);
            return result.Success ? Results.Ok(result) : Results.Conflict(result);
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

        endpoints.MapGet("/api/v1/mobile/platform/backups/{fileName}/download", async (
            string fileName, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.DownloadBackup, ct))
                return Results.Forbid();
            var path = await scheduled.GetBackupFilePathAsync(env, fileName);
            if (path is null) return Results.NotFound();
            try
            {
                var bytes = BackupFileProtector.Unprotect(await File.ReadAllBytesAsync(path, ct));
                return Results.File(bytes, "application/zip", fileName);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return Results.Problem(title: "Backup file integrity check failed",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }).RequireAuthorization("MobileBearer");

        endpoints.MapDelete("/api/v1/mobile/platform/backups/{fileName}", async (
            string fileName, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.DeleteBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            var deleted = await scheduled.DeleteBackupAsync(env, fileName, actor);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPut("/api/v1/mobile/platform/backups/schedule", async (
            ScheduledBackupSettings request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            try
            {
                await scheduled.SaveSettingsAsync(request, actor);
                return Results.Ok(new { saved = true });
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { error = "invalid_backup_schedule" });
            }
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/schedule/run", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            await scheduled.RunScheduledBackupAsync(env, forceRun: true);
            return Results.Ok(new { started = true });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");
    }
}
