using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace BuildingManagementMvc.Controllers;

/// <summary>Restore preview and execution operations for <see cref="BackupController"/>.</summary>
public partial class BackupController
{
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Restore
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Previews the restore.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(100 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 100 * 1024 * 1024)]
    [AdminPermission(AdminPermissions.RestoreBackup)]
    public async Task<IActionResult> PreviewRestore(IFormFile backupFile)
    {
        if (backupFile == null || backupFile.Length == 0)
        {
            TempData["Error"] = Loc.T("Upload_A_ZIP_File_First");
            return RedirectToAction(nameof(Index), new { tab = "restore" });
        }

        if (!backupFile.FileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            TempData["Error"] = Loc.T("The_File_Must_Be_A_ZIP");
            return RedirectToAction(nameof(Index), new { tab = "restore" });
        }

        try
        {
            using var stream = backupFile.OpenReadStream();
            var preview = await _backup.PreviewRestoreAsync(stream, backupFile.FileName, CurrentUserId);

            if (!preview.Success)
            {
                TempData["Error"] = Loc.T("Failed_To_Read_The_File");
                return RedirectToAction(nameof(Index), new { tab = "restore" });
            }

            return View("RestorePreview", preview);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup preview failed");
            TempData["Error"] = Loc.T("Failed_5");
            return RedirectToAction(nameof(Index), new { tab = "restore" });
        }
    }

    /// <summary>
    /// Executes the restore.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.RestoreBackup)]
    public async Task<IActionResult> ExecuteRestore(
        string restoreSessionId, List<string> collections, bool overwrite)
    {
        if (string.IsNullOrEmpty(restoreSessionId) || collections == null || collections.Count == 0)
        {
            TempData["Error"] = Loc.T("Incomplete_Data");
            return RedirectToAction(nameof(Index), new { tab = "restore" });
        }

        try
        {
            var result = await _backup.RestoreSessionAsync(restoreSessionId, collections, overwrite, CurrentUserId);
            return View("RestoreResult", result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Restore failed");
            TempData["Error"] = Loc.T("Failed_5");
            return RedirectToAction(nameof(Index), new { tab = "restore" });
        }
    }

}
