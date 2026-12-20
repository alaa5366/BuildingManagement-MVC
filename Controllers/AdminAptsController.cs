using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  AdminAptsController	إدارة الشقق للأدمن (فتح/إغلاق/تعطيل/تعديل)
// ============================================================

/// <summary>
/// Admin screens for managing the apartments of the current building: listing, editing, opening/closing, enabling/disabling, welcome messages and quick-login QR codes.
/// </summary>
/// <remarks>
/// Access: requires one of the roles <c>admin</c>.
/// </remarks>
[PlanFeature("building_management")]
[PlanFeature("resident_management")]
[Authorize(Roles = "admin")]
[AdminPermission(AdminPermissions.ManageResidents)]
public class AdminAptsController : Controller
{
    private readonly BuildingsService _buildings;
    private readonly ApartmentLifecycleService _apartmentLifecycle;
    private readonly QrSecurityService _qrSecurity;
    private readonly TargetQrService _targetQr;
    private readonly QrGeneratorService _qrGen;
    private readonly TargetWhatsAppService _targetWhatsApp;
    private readonly ApartmentRecoveryService _recovery;
    private readonly IAuditLogger _auditLogger;

    /// <summary>
    /// Initializes a new instance of the <see cref="AdminAptsController"/> class.
    /// </summary>
    public AdminAptsController(
        BuildingsService buildings,
        ApartmentLifecycleService apartmentLifecycle,
        QrSecurityService qrSecurity,
        TargetQrService targetQr,
        QrGeneratorService qrGen,
        TargetWhatsAppService targetWhatsApp,
        IAuditLogger auditLogger,
        ApartmentRecoveryService recovery)
    {
        _buildings = buildings;
        _apartmentLifecycle = apartmentLifecycle;
        _qrSecurity = qrSecurity;
        _targetQr = targetQr;
        _qrGen = qrGen;
        _targetWhatsApp = targetWhatsApp;
        _auditLogger = auditLogger;
        _recovery = recovery;
    }

    private string BuildingId => User.FindFirst("buildingId")!.Value;

    private string CurrentUserId =>
        User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "";

    // ============================================================
    // 1. Index
    // ============================================================
    /// <summary>
    /// Shows the main page of the admin apartments screen.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var building = await _buildings.GetByIdAsync(BuildingId);
        if (building == null) return NotFound();
        return View(building);
    }

    // ============================================================
    // 2. GenerateQuickQr
    // ============================================================
    /// <summary>
    /// Generates the quick QR.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateQuickQr(
        string aptId, int validityMinutes, bool oneTime, int maxUses)
    {
        if (validityMinutes is < 1 or > 60 || (!oneTime && maxUses is < 1 or > 100))
            return BadRequest(new { error = "invalid-qr-options" });

        var apt = await _targetQr.GetApartmentAsync(
            BuildingId, aptId, requireActive: true, HttpContext.RequestAborted);
        if (apt is null) return NotFound();

        var options = new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromMinutes(validityMinutes),
            OneTime = oneTime,
            MaxUses = oneTime ? 1 : maxUses
        };

        var token = _qrSecurity.GenerateQuickToken(options);
        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var quickUrl = $"{baseUrl}/Account/QuickLogin?token={token}";

        return Json(new
        {
            success = true,
            token,
            url = quickUrl,
            expiresIn = validityMinutes,
            oneTime,
            maxUses = options.MaxUses
        });
    }

    // ============================================================
    // 3. GenerateRecoveryQr
    // ============================================================
    /// <summary>
    /// Creates a five-minute, single-use resident login QR for an administrator-approved recovery.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateRecoveryQr(string aptId)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        if (User.HasClaim("impersonated", "true"))
            return Forbid();

        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";

        var baseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
        var result = await _recovery.IssueAsync(
            BuildingId, aptId, baseUrl, CurrentUserId, HttpContext.RequestAborted);

        if (result.Outcome == ApartmentRecoveryOutcome.NotFound)
            return NotFound();

        if (result.Outcome != ApartmentRecoveryOutcome.Issued)
        {
            TempData["Error"] = result.ErrorMessage;
            return RedirectToAction(nameof(Index));
        }

        ViewBag.BuildingName = result.View!.BuildingName;
        ViewBag.ApartmentId = result.View.ApartmentId;
        ViewBag.ApartmentNumber = result.View.ApartmentNumber;
        ViewBag.ApartmentPhone = result.View.ApartmentPhone;
        ViewBag.QuickUrl = result.View.QuickUrl;
        ViewBag.WhatsAppLink = result.View.WhatsAppLink;
        ViewBag.QrBase64 = result.View.QrBase64;
        ViewBag.ExpiresInMinutes = result.View.ExpiresInMinutes;
        return View("RecoveryQr");
    }

    /// <summary>Cancels a recovery QR code.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelRecoveryQr(string aptId)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        var result = await _recovery.CancelAsync(
            BuildingId, aptId, CurrentUserId, HttpContext.RequestAborted);
        if (result.Outcome == ApartmentRecoveryOutcome.NotFound) return NotFound();

        var revoked = result.Outcome == ApartmentRecoveryOutcome.Revoked;
        TempData[revoked ? "Success" : "Info"] = revoked
            ? "تم إلغاء رمز استعادة الدخول بنجاح."
            : "لا يوجد رمز استعادة نشط لهذه الشقة.";
        return RedirectToAction(nameof(Index));
    }

    // ============================================================
    // 3. GenerateWelcome
    // ============================================================
    /// <summary>
    /// Generates the welcome.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateWelcome(string aptId, int validityHours)
    {
        var apt = await _targetQr.GetApartmentAsync(
            BuildingId, aptId, requireActive: true, HttpContext.RequestAborted);
        if (apt is null) return NotFound();
        var baseUrl = $"{Request.Scheme}://{Request.Host}";

        var hours = validityHours <= 0 ? 24 : validityHours;
        if (hours > 72)
        {
            TempData["Error"] = "مدة رابط الترحيب يجب ألا تتجاوز 72 ساعة.";
            return RedirectToAction(nameof(Index));
        }

        var options = new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromHours(hours),
            OneTime = false,
            MaxUses = 5
        };

        var token = _qrSecurity.GenerateQuickToken(options);
        var quickUrl = $"{baseUrl}/Account/QuickLogin?token={token}";

        // رابط تعيين الـ PIN (مرة واحدة) — بدل ما نبعت الـ PIN نفسه
        var setPinToken = _qrSecurity.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = apt.BuildingId,
            AptId = apt.ApartmentId,
            AptNumber = apt.ApartmentNumber,
            FloorOrder = apt.FloorOrder,
            Validity = TimeSpan.FromHours(hours),
            OneTime = true,
            MaxUses = 1,
            Purpose = "setpin"
        });
        var setPinUrl = $"{baseUrl}/Account/SetPin?token={setPinToken}";

        var extra = new Dictionary<string, string>
        {
            ["setpin_link"] = setPinUrl,
            ["quick_link"] = quickUrl,
            ["login_url"] = WhatsAppTemplateService.BuildLoginUrl(baseUrl)
        };

        WhatsAppResultViewModel welcomeDraft;
        try
        {
            welcomeDraft = await _targetWhatsApp.GenerateAsync(
                BuildingId, apt.ApartmentId, "welcome", extra, baseUrl, HttpContext.RequestAborted)
                ?? throw new InvalidOperationException("تعذر العثور على بيانات الشقة في النظام المستهدف.");
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
        var messageText = welcomeDraft.Message;
        var waLink = welcomeDraft.Link;

        var qrPng = _qrGen.GeneratePng(quickUrl, 10);
        var qrBase64 = Convert.ToBase64String(qrPng);

        ViewBag.BuildingName = apt.BuildingName;
        ViewBag.BuildingNumber = apt.BuildingNumber;
        ViewBag.ApartmentNumber = apt.ApartmentNumber;
        ViewBag.ApartmentPhone = apt.Phone;
        ViewBag.FloorLabel = apt.FloorLabel;
        ViewBag.QuickUrl = quickUrl;
        ViewBag.MessageText = messageText;
        ViewBag.WhatsAppLink = waLink;
        ViewBag.QrBase64 = qrBase64;
        ViewBag.ValidityHours = hours;

        return View("WelcomeMessage");
    }

    // ============================================================
    // 4. OpenApartment
    // ============================================================
    /// <summary>
    /// Opens the apartment.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> OpenApartment(string aptId)
    {
        var result = await _apartmentLifecycle.OpenAsync(
            BuildingId, aptId, CurrentUserId, HttpContext.RequestAborted);

        if (result.Outcome == ApartmentLifecycleOutcome.NotFound)
            return NotFound();

        if (result.Outcome == ApartmentLifecycleOutcome.AlreadyOpen)
        {
            TempData["Error"] = Loc.T("The_Apartment_Is_Already_Open");
            return RedirectToAction("Index", "AdminHome");
        }

        TempData["Message"] = Loc.T("Apartment_N_Was_Opened_The_Resident", result.ApartmentNumber);
        return RedirectToAction("Index", "AdminHome");
    }

    // ============================================================
    // 5. CloseApartment
    // ============================================================
    /// <summary>
    /// Closes the apartment.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CloseApartment(string aptId, string? reason, string? returnUrl = null)
    {
        IActionResult Back() => !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction("Index", "AdminHome");

        var result = await _apartmentLifecycle.CloseAsync(
            BuildingId, aptId, reason, CurrentUserId, HttpContext.RequestAborted);

        if (result.Outcome == ApartmentLifecycleOutcome.NotFound)
            return NotFound();

        if (result.Outcome == ApartmentLifecycleOutcome.AlreadyClosed)
        {
            TempData["Error"] = Loc.T("The_Apartment_Is_Already_Closed");
            return Back();
        }

        TempData["Message"] = Loc.T("Apartment_N_Was_Closed", result.ApartmentNumber);
        return Back();
    }

    // ============================================================
    // 6. DisableApartment
    // ============================================================
    /// <summary>
    /// Disables the apartment.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableApartment(string aptId, string? reason)
    {
        var result = await _apartmentLifecycle.DisableAsync(
            BuildingId, aptId, reason, CurrentUserId, HttpContext.RequestAborted);

        if (result.Outcome == ApartmentLifecycleOutcome.NotFound)
            return NotFound();

        if (result.Outcome == ApartmentLifecycleOutcome.AlreadyDisabled)
        {
            TempData["Error"] = Loc.T("The_Apartment_Is_Already_Disabled");
            return RedirectToAction("Index", "AdminHome");
        }

        TempData["Message"] = Loc.T("Apartment_N_Was_Disabled", result.ApartmentNumber);
        return RedirectToAction("Index", "AdminHome");
    }

    // ============================================================
    // 7. EnableApartment
    // ============================================================
    /// <summary>
    /// Enables the apartment.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableApartment(string aptId, string? reason)
    {
        var result = await _apartmentLifecycle.EnableAsync(
            BuildingId, aptId, reason, CurrentUserId, HttpContext.RequestAborted);

        if (result.Outcome == ApartmentLifecycleOutcome.NotFound)
            return NotFound();

        if (result.Outcome == ApartmentLifecycleOutcome.AlreadyEnabled)
        {
            TempData["Error"] = Loc.T("The_Apartment_Is_Already_Enabled");
            return RedirectToAction("Index", "AdminHome");
        }

        TempData["Message"] = Loc.T("Apartment_N_Was_Enabled", result.ApartmentNumber);
        return RedirectToAction("Index", "AdminHome");
    }

    // ============================================================
    // 8. ✅ صفحة تعديل الشقة (GET) — هذه هي الدالة المفقودة
    // ============================================================
    /// <summary>
    /// Edits the admin apartments edit page.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> Edit(string aptId)
    {
        var building = await _buildings.GetByIdAsync(BuildingId);
        if (building == null) return NotFound();

        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        if (apt == null) return NotFound();

        var floor = building.Floors.FirstOrDefault(f => f.Id == apt.FloorId);

        ViewBag.Building = building;
        ViewBag.Floor = floor;

        return View(apt);
    }

    // ============================================================
    // 9. صفحة تعديل الشقة (POST)
    // ============================================================
    /// <summary>
    /// Handles the edit form submission of the admin apartments screen.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(
        string aptId,
        string owner,
        string label,
        string phone,
        decimal monthlyFee,
        string? notes,
        string? email)
    {
        var building = await _buildings.GetByIdAsync(BuildingId);
        if (building == null) return NotFound();

        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        if (apt == null) return NotFound();

        if (string.IsNullOrWhiteSpace(owner))
        {
            TempData["Error"] = Loc.T("All_Fields_Are_Required");
            return RedirectToAction(nameof(Edit), new { aptId });
        }

        // الـ PIN مش بيتغير من هنا: الحساب الشخصي للساكن بيتم عبر Residents/QR.

        try
        {
            // 1. تحديث جدول الشقق
            await _buildings.UpdateApartmentAsync(
                BuildingId, aptId,
                owner, label ?? "", phone ?? "", "",
                monthlyFee, notes ?? "", email);

            // 2. ✅ تحديث جدول السكان باستخدام الدالة المركزية

            await _auditLogger.LogAsync(
                action: "apartment.updated",
                buildingId: building.Id,
                apartmentId: aptId,
                userId: CurrentUserId,
                userRole: "admin",
                metadata: new { aptNumber = apt.Number, aptOwner = owner },
                severity: "info");

            TempData["Message"] = Loc.T("Updated");
        }
        catch (Exception)
        {
            TempData["Error"] = Loc.T("Update_Failed");
        }

        return RedirectToAction(nameof(Edit), new { aptId });
    }

}
