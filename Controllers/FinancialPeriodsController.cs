using System.Security.Claims;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>
/// Administrative financial-period lifecycle actions (finding DB11). Period closing is
/// available to building-scoped administrators via the wallet page.
/// </summary>
[Authorize(Roles = "admin")]
[PlanFeature("wallet")]
[AdminPermission(AdminPermissions.ManageWallet)]
public sealed class FinancialPeriodsController(
    FinancialPeriodCloseService periodClose,
    TargetAccountIdentityResolver identityResolver) : Controller
{
    private string? BuildingId => User.FindFirstValue("buildingId");

    /// <summary>
    /// Closes an open building-local financial period after verifying that all deposits and
    /// ledger transactions in the period are finalized.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [AdminPermission(AdminPermissions.ManageWallet)]
    public async Task<IActionResult> Close(string periodId, string? month, string? reason)
    {
        var buildingId = BuildingId;
        if (string.IsNullOrWhiteSpace(buildingId) || !Guid.TryParse(periodId, out var parsedPeriodId))
        {
            TempData["Error"] = "معرّف الفترة المالية غير صالح.";
            return RedirectToAction("Index", "Wallet", new { month });
        }

        var actorAccountId = await identityResolver.ResolveAsync(User, HttpContext.RequestAborted);
        if (actorAccountId is null)
        {
            TempData["Error"] = "تعذر تحديد حساب المسؤول في النظام المستهدف.";
            return RedirectToAction("Index", "Wallet", new { month });
        }

        try
        {
            await periodClose.CloseAsync(
                buildingId, parsedPeriodId, actorAccountId.Value, reason, HttpContext.RequestAborted);
            TempData["Message"] = "تم إغلاق الفترة المالية بنجاح.";
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception)
        {
            TempData["Error"] = "تعذر إغلاق الفترة المالية. لم يتم تعديل حالة الفترة.";
        }

        return RedirectToAction("Index", "Wallet", new { month });
    }
}
