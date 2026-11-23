﻿using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  AdminHomeController â€” لوحة تحكم الأدمن الرئيسية (Building Map)
// ============================================================
/// <summary>
/// Admin dashboard: building map, apartment details modal and key statistics.
/// </summary>
/// <remarks>
/// Access: requires one of the roles <c>admin</c>.
/// </remarks>
[Authorize(Roles = "admin")]
[BuildingManagementMvc.Attributes.PlanFeature("building_management")]
public class AdminHomeController : Controller
{
    private readonly TargetWalletReadService _targetWallet;
    private readonly BuildingMapService _map;
    private readonly TenantFeatureEntitlementService _featureEntitlements;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminHomeController"/> class.
    /// </summary>
    public AdminHomeController(TargetWalletReadService targetWallet, BuildingMapService map, TenantFeatureEntitlementService featureEntitlements)
    {
        _targetWallet = targetWallet;
        _map = map;
        _featureEntitlements = featureEntitlements;
    }

    /// <summary>
    /// Shows the main page of the admin home screen.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var buildingId = User.FindFirstValue("buildingId");
        if (string.IsNullOrEmpty(buildingId)) return NotFound();

        var building = await _targetWallet.GetBuildingShellAsync(buildingId, null, HttpContext.RequestAborted);
        if (building == null) return NotFound();

        var features = await _featureEntitlements.GetEnabledFeaturesForPrincipalAsync(User, HttpContext.RequestAborted);
        bool HasFeature(string key) => features is null || features.Contains(key);
        ViewBag.HasWalletFeature = HasFeature("wallet");
        ViewBag.HasPresenceFeature = HasFeature("presence");
        ViewBag.HasQrFeature = HasFeature("qr_access");
        ViewBag.HasReportsFeature = HasFeature("reports");
        ViewBag.HasDvrFeature = HasFeature("dvr_cctv");
        ViewBag.HasResidentFeature = HasFeature("resident_management");
        var currentMonth = HasFeature("wallet")
            ? await _targetWallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: HttpContext.RequestAborted)
            : DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var vm = await _map.BuildAsync(building, currentMonth, HasFeature("wallet"), HasFeature("presence"));

        return View(vm);
    }
    // ============================================================
    // âœ… Phase 24.3 â€” Apartment Details (AJAX)
    // ============================================================
    /// <summary>
    /// Returns the apartment details modal (partial view) shown from the building map.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> ApartmentDetails(string aptId)
    {
        var buildingId = User.FindFirstValue("buildingId");
        if (string.IsNullOrEmpty(buildingId)) return Unauthorized();

        var building = await _targetWallet.GetBuildingShellAsync(
            buildingId, aptId, HttpContext.RequestAborted);
        if (building == null) return NotFound();

        var features = await _featureEntitlements.GetEnabledFeaturesForPrincipalAsync(User, HttpContext.RequestAborted);
        bool HasFeature(string key) => features is null || features.Contains(key);
        ViewBag.HasWalletFeature = HasFeature("wallet");
        ViewBag.HasPresenceFeature = HasFeature("presence");
        ViewBag.HasQrFeature = HasFeature("qr_access");
        ViewBag.HasInvoicesFeature = HasFeature("invoices");
        ViewBag.HasWhatsAppFeature = HasFeature("whatsapp");
        ViewBag.HasResidentFeature = HasFeature("resident_management");
        var currentMonth = HasFeature("wallet")
            ? await _targetWallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: HttpContext.RequestAborted)
            : DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        var vm = await _map.GetApartmentDetailsAsync(building, aptId, currentMonth, HasFeature("wallet"), HasFeature("presence"));
        if (vm == null) return NotFound();

        return PartialView("_ApartmentDetailsModal", vm);
    }
}
