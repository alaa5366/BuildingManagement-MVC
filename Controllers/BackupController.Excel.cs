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

/// <summary>Excel template, import and confirmation operations for <see cref="BackupController"/>.</summary>
public partial class BackupController
{
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Excel
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Downloads the template.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.ManageBuildings)]
    public IActionResult DownloadTemplate()
    {
        try
        {
            var issuedBy = User.Identity?.Name ?? "superadmin";
            var bytes = _template.GenerateTemplate(null, issuedBy);
            var fileName = $"building-import-template-{DateTime.Now:yyyyMMdd-HHmm}.xlsx";
            return File(bytes,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Backup] DownloadTemplate failed");
            TempData["Error"] = Loc.T("Failed_To_Download_The_Template");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }
    }

    /// <summary>
    /// Uploads the excel.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(10 * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 10 * 1024 * 1024)]
    [AdminPermission(AdminPermissions.ManageBuildings)]
    public async Task<IActionResult> UploadExcel(IFormFile excelFile)
    {
        if (excelFile == null || excelFile.Length == 0)
        {
            TempData["Error"] = Loc.T("No_File_Was_Uploaded");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }

        var ext = Path.GetExtension(excelFile.FileName).ToLowerInvariant();
        if (ext != ".xlsx")
        {
            TempData["Error"] = Loc.T("The_File_Must_Be_In_Xlsx");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }

        try
        {
            using var stream = excelFile.OpenReadStream();
            var result = _import.ValidateFile(stream);

            if (!result.IsSuccess || result.Data == null)
            {
                TempData["Error"] = result.Error ?? Loc.T("The_File_Is_Invalid");
                return RedirectToAction(nameof(Index), new { tab = "import" });
            }

            var json = System.Text.Json.JsonSerializer.Serialize(result.Data);
            TempData["ImportDataJson"] = json;

            return View("ConfirmImport", result.Data);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Backup] UploadExcel failed");
            TempData["Error"] = Loc.T("Failed_To_Read_The_File");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }
    }

    /// <summary>
    /// Confirms the import.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.ManageBuildings)]
    public async Task<IActionResult> ConfirmImport(
    [FromServices] ExcelImportService importService)
    {
        var json = TempData["ImportDataJson"] as string;
        if (string.IsNullOrEmpty(json))
        {
            TempData["Error"] = Loc.T("The_Session_Has_Expired_Upload_The");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }

        BuildingImportData? data;
        try
        {
            data = System.Text.Json.JsonSerializer.Deserialize<BuildingImportData>(json);
        }
        catch
        {
            TempData["Error"] = Loc.T("The_Data_Is_Corrupted_Upload_The");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }

        if (data == null || data.Apartments.Count == 0)
        {
            TempData["Error"] = Loc.T("The_Data_Is_Incomplete_Upload_The");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }

        string? createdBuildingId = null;
        try
        {
            if (string.IsNullOrWhiteSpace(data.BuildingNumber))
            {
                data.BuildingNumber = await importService.GenerateBuildingNumberAsync();
            }

            var (buildingId, buildingNumber) = await _buildings.CreateAsync(
                data.Name, data.AdminPin, data.AdminWhatsapp, data.LogoUrl, data.BuildingNumber,
                addDefaultExpenseCategories: true,
                addDefaultRevenueCategories: true);
            createdBuildingId = buildingId;

            var building = await _buildings.GetByIdAsync(buildingId);
            if (building == null)
                throw new InvalidOperationException("The imported building could not be reloaded after creation.");

            var floorsGrouped = data.Apartments
                .GroupBy(a => new { a.FloorLabel, a.FloorOrder })
                .OrderBy(g => g.Key.FloorOrder)
                .ToList();

            int globalAptNumber = 1;
            var apartmentIdsByImportRow = new Dictionary<ApartmentImportData, string>();

            foreach (var group in floorsGrouped)
            {
                var floorId = Guid.NewGuid().ToString("N");
                building.Floors.Add(new Floor
                {
                    Id = floorId,
                    Label = group.Key.FloorLabel,
                    Order = group.Key.FloorOrder
                });

                foreach (var aptData in group.OrderBy(a => a.AptNumber))
                {
                    var phone = AuthHelpers.NormalizePhone(aptData.WhatsApp);
                    var aptId = Guid.NewGuid().ToString("N");

                    int finalAptNumber = aptData.AptNumber > 0
                        ? aptData.AptNumber
                        : globalAptNumber++;

                    building.Apartments.Add(new Apartment
                    {
                        Id = aptId,
                        FloorId = floorId,
                        Number = finalAptNumber,
                        Owner = aptData.Owner,
                        Phone = phone,
                        MonthlyFee = aptData.MonthlyFee,
                        Pin = "",
                        Closed = aptData.Status.Equals("closed", StringComparison.OrdinalIgnoreCase),
                        Label = aptData.AptLabel,
                        Notes = aptData.Notes,
                        CloseDate = aptData.Status.Equals("closed", StringComparison.OrdinalIgnoreCase)
                            ? DateTime.UtcNow.ToString("o") : null,
                        OpenDate = DateTime.UtcNow.ToString("o"),
                        Disabled = aptData.IsDisabled,
                        DisabledReason = aptData.IsDisabled ? aptData.ClosedReason : ""
                    });
                    apartmentIdsByImportRow.Add(aptData, aptId);
                }
            }

            await _buildings.SaveFullAsync(building);

            // Group apartments by their phone/PIN pair. One account can therefore own several
            // apartments on a floor, while the same contact phone can identify separate accounts
            // when each account has a different PIN.
            var residentGroups = data.Apartments
                .Where(item => !string.IsNullOrWhiteSpace(item.Owner) && item.Owner.Trim() != "0")
                .GroupBy(item => new
                {
                    Phone = AuthHelpers.NormalizePhone(item.WhatsApp),
                    item.Pin
                })
                .ToList();

            var adminPhone = AuthHelpers.NormalizePhone(data.AdminWhatsapp);
            var importedAccounts = residentGroups.Select(group => new ImportedResidentAccount(
                group.First().Owner.Trim(),
                group.Key.Phone!,
                group.Key.Pin,
                group.Select(item => apartmentIdsByImportRow[item]).ToArray(),
                string.Equals(group.Key.Phone, adminPhone, StringComparison.Ordinal)
                    && string.Equals(group.Key.Pin, data.AdminPin, StringComparison.Ordinal)))
                .ToList();

            // If the building-admin phone/PIN is not one of the resident identities, create a
            // separate building-scoped administrator account. If it matches, that same account
            // receives both BuildingAdmin and its apartment-scoped Resident permissions.
            if (!importedAccounts.Any(item => item.IsBuildingAdmin))
            {
                importedAccounts.Add(new ImportedResidentAccount(
                    $"{data.Name} Admin",
                    adminPhone!,
                    data.AdminPin,
                    Array.Empty<string>(),
                    true));
            }

            var residentService = HttpContext.RequestServices.GetRequiredService<ResidentsService>();
            var importedAccountCount = await residentService.CreateImportedAccountsAsync(
                buildingId, importedAccounts, CurrentUserId);

            TempData["Message"] = $"تم استيراد العمارة {data.Name} بنجاح: {data.Apartments.Count} شقة و{importedAccountCount} حساب، مع صلاحية أدمن واحدة.";
            return RedirectToAction("Details", "Buildings", new { id = buildingId });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "[Backup] ConfirmImport failed");
            if (!string.IsNullOrWhiteSpace(createdBuildingId))
            {
                try
                {
                    await _buildings.DeleteAsync(createdBuildingId);
                }
                catch (Exception cleanupException)
                {
                    _logger.LogError(cleanupException, "[Backup] Failed to roll back incomplete Excel import {BuildingId}", createdBuildingId);
                }
            }
            TempData["Error"] = Loc.T("Import_Failed");
            return RedirectToAction(nameof(Index), new { tab = "import" });
        }
    }

}
