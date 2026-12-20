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

/// <summary>JSON and Excel export operations for <see cref="BackupController"/>.</summary>
public partial class BackupController
{
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    // Export
    // â•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گâ•گ
    /// <summary>
    /// Exports the JSON.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.DownloadBackup)]
    public async Task<IActionResult> ExportJson(string id)
    {
        var building = await _buildings.GetByIdAsync(id);
        if (building == null) return NotFound();

        var json = System.Text.Json.JsonSerializer.Serialize(building, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        var fileName = $"{building.BuildingNumber}-{DateTime.Now:yyyyMMdd-HHmm}.json";
        return File(bytes, "application/json", fileName);
    }

    /// <summary>
    /// Exports the all JSON.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.DownloadBackup)]
    public async Task<IActionResult> ExportAllJson()
    {
        var buildings = await _buildings.GetSummariesWithCountsAsync();

        var wrapper = new
        {
            exportedAt = DateTime.UtcNow.ToString("o"),
            exportedBy = User.Identity?.Name ?? "superadmin",
            count = buildings.Count,
            buildings
        };

        var json = System.Text.Json.JsonSerializer.Serialize(wrapper, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });

        var bytes = System.Text.Encoding.UTF8.GetBytes(json);
        var fileName = $"all-buildings-{DateTime.Now:yyyyMMdd-HHmm}.json";
        return File(bytes, "application/json", fileName);
    }

    /// <summary>
    /// Exports the excel.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    [AdminPermission(AdminPermissions.DownloadBackup)]
    public async Task<IActionResult> ExportExcel(string id)
    {
        var building = await _buildings.GetByIdAsync(id);
        if (building == null) return NotFound();

        using var workbook = new XLWorkbook();

        var infoSheet = workbook.Worksheets.Add("Building Info");
        infoSheet.Cell(1, 1).Value = "ط§ظ„ط­ظ‚ظ„";
        infoSheet.Cell(1, 2).Value = "ط§ظ„ظ‚ظٹظ…ط©";
        infoSheet.Cell(2, 1).Value = "Building Name";
        infoSheet.Cell(2, 2).Value = building.Name;
        infoSheet.Cell(3, 1).Value = "Building Number";
        infoSheet.Cell(3, 2).Value = building.BuildingNumber;
        infoSheet.Cell(4, 1).Value = "Admin PIN";
        infoSheet.Cell(4, 2).Value = ""; // ظ„ط§ ظ†طµط¯ظ‘ط± ط§ظ„ظ€ PIN
        infoSheet.Cell(5, 1).Value = "Admin WhatsApp";
        infoSheet.Cell(5, 2).Value = building.AdminWhatsapp;
        infoSheet.Cell(6, 1).Value = "Logo URL";
        infoSheet.Cell(6, 2).Value = building.LogoUrl;

        var aptsSheet = workbook.Worksheets.Add("Floors & Apartments");
        var headers = new[]
        {
            "Floor Label", "Floor Order", "Apt Number", "Owner",
            "WhatsApp", "PIN", "Monthly Fee", "Apt Label",
            "Status", "Closed Reason", "Notes"
        };
        for (int i = 0; i < headers.Length; i++)
            aptsSheet.Cell(1, i + 1).Value = headers[i];

        int row = 2;
        foreach (var floor in building.Floors.OrderBy(f => f.Order))
        {
            var apts = building.Apartments.Where(a => a.FloorId == floor.Id).OrderBy(a => a.Number).ToList();
            foreach (var apt in apts)
            {
                aptsSheet.Cell(row, 1).Value = floor.Label;
                aptsSheet.Cell(row, 2).Value = floor.Order;
                aptsSheet.Cell(row, 3).Value = apt.Number;
                aptsSheet.Cell(row, 4).Value = apt.Owner;
                aptsSheet.Cell(row, 5).Value = apt.Phone;
                aptsSheet.Cell(row, 6).Value = ""; // ظ„ط§ ظ†طµط¯ظ‘ط± ط§ظ„ظ€ PIN
                aptsSheet.Cell(row, 7).Value = apt.MonthlyFee;
                aptsSheet.Cell(row, 8).Value = apt.Label;
                aptsSheet.Cell(row, 9).Value = apt.Closed ? "closed" : "open";
                aptsSheet.Cell(row, 10).Value = "";
                aptsSheet.Cell(row, 11).Value = apt.Notes;
                row++;
            }
        }

        var expSheet = workbook.Worksheets.Add("Expense Categories");
        expSheet.Cell(1, 1).Value = "Name";
        expSheet.Cell(1, 2).Value = "Color";
        expSheet.Cell(1, 3).Value = "Active";
        row = 2;
        foreach (var cat in building.ExpenseCategories)
        {
            expSheet.Cell(row, 1).Value = cat.Name;
            expSheet.Cell(row, 2).Value = cat.Color;
            expSheet.Cell(row, 3).Value = cat.Active;
            row++;
        }

        var revSheet = workbook.Worksheets.Add("Revenue Categories");
        revSheet.Cell(1, 1).Value = "Name";
        revSheet.Cell(1, 2).Value = "Color";
        revSheet.Cell(1, 3).Value = "Active";
        row = 2;
        foreach (var cat in building.RevenueCategories)
        {
            revSheet.Cell(row, 1).Value = cat.Name;
            revSheet.Cell(row, 2).Value = cat.Color;
            revSheet.Cell(row, 3).Value = cat.Active;
            row++;
        }

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);

        var fileName = $"{building.BuildingNumber}-{DateTime.Now:yyyyMMdd-HHmm}.xlsx";
        return File(ms.ToArray(),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }
}
