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
// ============================================================
//  BackupController	ظ†ط³ط® ط§ط­طھظٹط§ط·ظٹ ظˆط§ط³طھظٹط±ط§ط¯ (ZIP + Excel + Scheduled)
// ============================================================

/// <summary>
/// Super admin tools for full backups, restore, Excel building import, JSON export and scheduled-backup settings.
/// </summary>
/// <remarks>
/// Access: requires one of the roles <c>superadmin</c>.
/// </remarks>
[Authorize(Roles = "superadmin")]
public partial class BackupController : Controller
{
    private readonly BuildingsService _buildings;
    private readonly ExcelTemplateService _template;
    private readonly ExcelImportService _import;
    private readonly BackupService _backup;
    private readonly ScheduledBackupService _scheduled;
    private readonly IWebHostEnvironment _env;
    private readonly ILogger<BackupController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupController"/> class.
    /// </summary>
    public BackupController(
        BuildingsService buildings,
        ExcelTemplateService template,
        ExcelImportService import,
        BackupService backup,
        ScheduledBackupService scheduled,
        IWebHostEnvironment env,
        ILogger<BackupController> logger)
    {
        _buildings = buildings;
        _template = template;
        _import = import;
        _backup = backup;
        _scheduled = scheduled;
        _env = env;
        _logger = logger;
    }

    private string CurrentUserId =>
        User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "";

    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Index
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Shows the main page of the backup screen.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.ViewBackups)]
    public async Task<IActionResult> Index(string? tab = "overview")
    {
        var buildings = await _buildings.GetSummariesWithCountsAsync();
        var stats = await _backup.GetStatsAsync();
        var backupFiles = _scheduled.ListBackupFiles(_env);
        var settings = await _scheduled.GetSettingsAsync();
        var history = await _scheduled.GetHistoryAsync(_env, 50);

        ViewBag.Buildings = buildings;
        ViewBag.Stats = stats;
        ViewBag.BackupFiles = backupFiles;
        ViewBag.Settings = settings;
        ViewBag.History = history;
        ViewBag.ActiveTab = tab;

        ViewBag.TotalCollections = stats.Count;
        ViewBag.TotalDocuments = stats.Sum(s => s.DocCount);
        ViewBag.TotalBuildings = buildings.Count;
        ViewBag.TotalBackups = backupFiles.Count;
        ViewBag.LastScheduledRun = settings.LastRunAt;
        ViewBag.LastScheduledStatus = settings.LastRunStatus;
        ViewBag.AvailableCollections = BackupService.GetKnownCollections();

        return View();
    }

    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Backup ZIP
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Handles the create form submission of the backup screen.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.CreateBackup)]
    public async Task<IActionResult> Create(List<string> collections)
    {
        if (collections == null || collections.Count == 0)
        {
            TempData["Error"] = Loc.T("Select_At_Least_One_Collection");
            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }

        try
        {
            var (bytes, result) = await _backup.CreateBackupAsync(collections, CurrentUserId);
            if (!result.Success)
            {
                _logger.LogError("Backup creation was incomplete: {Errors}", string.Join("; ", result.Errors));
                TempData["Error"] = Loc.T("Creation_Failed");
                return RedirectToAction(nameof(Index), new { tab = "backup" });
            }

            TempData["Message"] = Loc.T("Backup_Created_N_Collections_N_Documents", result.Collections.Count, result.TotalDocuments);
            return File(bytes, "application/zip", result.FileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Backup create failed");
            TempData["Error"] = Loc.T("Creation_Failed");
            return RedirectToAction(nameof(Index), new { tab = "backup" });
        }
    }

    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Scheduled
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Saves the scheduled settings.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.CreateBackup)]
    public async Task<IActionResult> SaveScheduledSettings(ScheduledBackupSettings model)
    {
        if (model.Enabled && (model.Collections == null || model.Collections.Count == 0))
        {
            TempData["Error"] = Loc.T("You_Must_Select_At_Least_One");
            return RedirectToAction(nameof(Index), new { tab = "scheduled" });
        }

        try
        {
            await _scheduled.SaveSettingsAsync(model, CurrentUserId);
            TempData["Message"] = Loc.T("Settings_Saved");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "SaveScheduledSettings failed");
            TempData["Error"] = Loc.T("Save_Failed_2");
        }

        return RedirectToAction(nameof(Index), new { tab = "scheduled" });
    }

    /// <summary>
    /// Runs the now.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.CreateBackup)]
    public async Task<IActionResult> RunNow()
    {
        try
        {
            await _scheduled.RunScheduledBackupAsync(_env, forceRun: true);
            TempData["Message"] = Loc.T("Backup_Created");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "RunNow failed");
            TempData["Error"] = Loc.T("Failed_5");
        }
        return RedirectToAction(nameof(Index), new { tab = "scheduled" });
    }

    /// <summary>
    /// Downloads the backup.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.DownloadBackup)]
    public async Task<IActionResult> DownloadBackup(string fileName)
    {
        var path = await _scheduled.GetBackupFilePathAsync(_env, fileName);
        if (path == null) return NotFound();

        // ط§ظ„ظ…ظ„ظپ ظ…ط´ظپظ‘ط± ط¹ظ„ظ‰ ط§ظ„ط³ظٹط±ظپط± â€” ط¨ظ†ظپظƒظ‘ظ‡ ظ‡ظ†ط§ ط¹ط´ط§ظ† ط§ظ„ط£ط¯ظ…ظ† ظٹظ†ط²ظ‘ظ„ ZIP ط¹ط§ط¯ظٹ (ظˆظٹظ‚ط¯ط± ظٹط³طھط¹ظٹط¯ظ‡)
        var bytes = BackupFileProtector.Unprotect(await System.IO.File.ReadAllBytesAsync(path));
        return File(bytes, "application/zip", fileName);
    }

    /// <summary>
    /// Deletes the backup.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.DeleteBackup)]
    public async Task<IActionResult> DeleteBackup(string fileName)
    {
        var ok = await _scheduled.DeleteBackupAsync(_env, fileName, CurrentUserId);
        TempData[ok ? "Message" : "Error"] = ok ? Loc.T("Deleted_2") : Loc.T("File_Not_Found");
        return RedirectToAction(nameof(Index), new { tab = "scheduled" });
    }

}
