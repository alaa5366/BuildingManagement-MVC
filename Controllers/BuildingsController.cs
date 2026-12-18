using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.Models;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  BuildingsController	إدارة العمارات (SuperAdmin)
// ============================================================
/// <summary>
/// Super admin screens for managing buildings, floors, apartments, QR code sheets and the entry points for admin/resident impersonation.
/// </summary>
/// <remarks>
/// Access: any signed-in user (roles are checked per action).
/// </remarks>
[Authorize]
public class BuildingsController : Controller
{
    private readonly BuildingsService _service;
    private readonly QrCodePdfService _qrPdf;
    private readonly ResidentsService _residents;
    private readonly ILogger<BuildingsController> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="BuildingsController"/> class.
    /// </summary>
    public BuildingsController(
        BuildingsService service,
        QrCodePdfService qrPdf,
        ResidentsService residents,
        ILogger<BuildingsController> log)
    {
        _service = service;
        _qrPdf = qrPdf;
        _residents = residents;
        _log = log;
    }

    // ═══════════════════════════════════════════════════════════
    // Index — SuperAdmin فقط
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Shows the main page of the buildings screen.
    /// </summary>
    /// <remarks>
    /// Requires one of the roles <c>superadmin</c>.
    /// </remarks>
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> Index(int page = 1, int pageSize = 50)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var paged = await _service.GetSummariesPagedAsync(page, pageSize);

        ViewBag.RouteValues = new Dictionary<string, string?>
        {
            ["pageSize"] = pageSize.ToString()
        };

        return View(paged);
    }

    // ═══════════════════════════════════════════════════════════
    // Create — SuperAdmin فقط
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Creates the buildings create page.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Requires one of the roles <c>superadmin</c>.
    /// </remarks>
    [HttpGet]
    [Authorize(Roles = "superadmin")]
    public IActionResult Create() => View();

    /// <summary>
    /// Handles the create form submission of the buildings screen.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires one of the roles <c>superadmin</c>.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> Create(
        string name,
        string? buildingNumber,
        string adminPin,
        string adminWhatsapp,
        string? logoUrl,
        bool addDefaultExpenseCategories = false,
        bool addDefaultRevenueCategories = false)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length < 2 || name.Length > 100)
        {
            ModelState.AddModelError("", Loc.T("Building_Name_Is_Required_2_To"));
            return View();
        }

        if (string.IsNullOrWhiteSpace(adminPin) || adminPin.Length is < 6 or > 12 || !adminPin.All(char.IsDigit))
        {
            ModelState.AddModelError("", Loc.T("PIN_Must_Be_6_To_12_Digits"));
            return View();
        }

        if (string.IsNullOrWhiteSpace(adminWhatsapp))
        {
            ModelState.AddModelError("", Loc.T("Admin_WhatsApp_Number_Is_Required"));
            return View();
        }

        var phoneClean = adminWhatsapp.Replace("+", "").Trim();
        if (!phoneClean.All(char.IsDigit) || phoneClean.Length < 7)
        {
            ModelState.AddModelError("", Loc.T("Admin_WhatsApp_Number_Is_Invalid_Digits"));
            return View();
        }

        if (!string.IsNullOrWhiteSpace(buildingNumber))
        {
            if (!System.Text.RegularExpressions.Regex.IsMatch(buildingNumber.Trim(), @"^BLD-\d{3}$"))
            {
                ModelState.AddModelError("", Loc.T("Building_Number_Must_Be_In_The"));
                return View();
            }
        }

        var (id, number) = await _service.CreateAsync(
            name.Trim(),
            adminPin.Trim(),
            adminWhatsapp.Trim(),
            logoUrl?.Trim(),
            buildingNumber?.Trim(),
            addDefaultExpenseCategories,
            addDefaultRevenueCategories
        );

        TempData["Message"] = Loc.T("Building_N_Created_Successfully", number);
        return RedirectToAction("Details", new { id });
    }

    // ═══════════════════════════════════════════════════════════
    // Details — SuperAdmin + Admin
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Shows the details page of the buildings screen.
    /// </summary>
    /// <remarks>
    /// Requires one of the roles <c>superadmin,admin</c>.
    /// </remarks>
    [PlanFeature("building_management")]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> Details(string id)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, id, StringComparison.Ordinal))
            return Forbid();

        var building = await _service.GetByIdAsync(id);
        if (building == null) return NotFound();
        return View(building);
    }

    // Edit - SuperAdmin + Admin (own building)
    /// <summary>
    /// Shows the edit page of a building.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Requires <c>superadmin</c>, or <c>admin</c> for its own building.
    /// </remarks>
    [HttpGet]
    [PlanFeature("building_management")]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> Edit(string id)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, id, StringComparison.Ordinal))
            return Forbid();

        var building = await _service.GetByIdAsync(id);
        if (building == null) return NotFound();
        return View(building);
    }

    /// <summary>
    /// Handles the edit form submission of a building.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires <c>superadmin</c>, or <c>admin</c> for its own building.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [PlanFeature("building_management")]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> Edit(
        string id, string name, string? buildingNumber, string? adminWhatsapp, string? logoUrl)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, id, StringComparison.Ordinal))
            return Forbid();

        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length < 2)
        {
            ModelState.AddModelError("", Loc.T("Building_Name_Is_Required_2_To"));
            var current = await _service.GetByIdAsync(id);
            if (current == null) return NotFound();
            return View(current);
        }

        try
        {
            await _service.UpdateAsync(id, name, buildingNumber, adminWhatsapp, logoUrl);
            TempData["Message"] = Loc.T("Building_Updated_Successfully");
            return RedirectToAction(nameof(Details), new { id });
        }
        catch (InvalidOperationException ex)
        {
            ModelState.AddModelError("", ex.Message);
            var current = await _service.GetByIdAsync(id);
            if (current == null) return NotFound();
            return View(current);
        }
    }
    // ═══════════════════════════════════════════════════════════
    // QrCodes - SuperAdmin only
    /// <summary>
    /// Shows the printable sheet of QR codes for the admin and for every apartment of a building.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Requires one of the roles <c>superadmin</c>.
    /// </remarks>
    [HttpGet]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> QrCodes(string id)
    {
        var building = await _service.GetByIdAsync(id);
        if (building == null) return NotFound();
        return View(building);
    }

    // ═══════════════════════════════════════════════════════════
    // QrCodesPdf — SuperAdmin فقط
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Downloads the QR code sheet of a building as a PDF.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Requires one of the roles <c>superadmin</c>.
    /// </remarks>
    [HttpGet]
    [Authorize(Roles = "superadmin")]
    public async Task<IActionResult> QrCodesPdf(string id)
    {
        var building = await _service.GetByIdAsync(id);
        if (building == null) return NotFound();

        var baseUrl = $"{Request.Scheme}://{Request.Host}";
        var pdfBytes = _qrPdf.GenerateQrCodesPdf(building, baseUrl);
        var fileName = $"QR-Codes-{building.BuildingNumber}-{DateTime.Now:yyyyMMdd}.pdf";

        return File(pdfBytes, "application/pdf", fileName);
    }

    // ═══════════════════════════════════════════════════════════
    // Delete — SuperAdmin فقط
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Handles the delete form submission of the buildings screen.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires <c>superadmin</c>, or <c>admin</c> for its own building.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> Delete(string id)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, id, StringComparison.Ordinal))
            return Forbid();

        await _service.DeleteAsync(id);

        TempData["Message"] = Loc.T("Building_Deleted_Successfully");
        if (!User.IsInRole("superadmin"))
            return RedirectToAction("Logout", "Account");
        return RedirectToAction("Index");
    }

    // ═══════════════════════════════════════════════════════════
    // AddFloor — SuperAdmin + Admin (own building)
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Adds the floor.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires <c>superadmin</c>, or <c>admin</c> for its own building.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> AddFloor(
        string buildingId, string label, string aptOwners, string aptPhones, string aptPins,
        string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        var owners = (aptOwners ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var phones = (aptPhones ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var pins = (aptPins ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        // An empty PIN list means the shared bootstrap PIN; every resident must
        // replace it on first sign-in anyway.
        var pairCount = Math.Min(owners.Length, phones.Length);
        if (pins.Length == 0)
            pins = Enumerable.Repeat("111111", pairCount).ToArray();

        var count = Math.Min(pairCount, pins.Length);
        var apts = new List<(string Name, string Phone, string Pin)>();
        for (var i = 0; i < count; i++) apts.Add((owners[i], phones[i], pins[i]));

        if (apts.Count == 0 || apts.Any(a => a.Name.Length < 2 ||
            string.IsNullOrWhiteSpace(a.Phone) || a.Pin.Length is < 6 or > 12 || !a.Pin.All(char.IsDigit)))
        {
            TempData["Error"] = Loc.T("Resident_Names_Phones_And_Pins_Must_Match");
            return RedirectBack(buildingId, returnUrl);
        }

        var (_, created) = await _service.AddFloorAsync(buildingId, label, apts);
        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        var failed = 0;
        foreach (var apt in created)
        {
            try
            {
                await _residents.CreateAsync(
                    buildingId, apt.ApartmentId, apt.Owner, apt.Phone, apt.Phone, email: null,
                    isPrimary: true, isOwner: true, createdBy: actorId, initialPin: apt.Pin);
            }
            catch (Exception ex)
            {
                failed++;
                _log.LogWarning(ex,
                    "Resident registration failed for the new apartment {ApartmentId} in building {BuildingId}",
                    apt.ApartmentId, buildingId);
            }
        }

        TempData[failed == 0 ? "Message" : "Error"] = failed == 0
            ? Loc.T("Floor_Added_Successfully")
            : Loc.T("Floor_Added_Resident_Login_Failed", failed);
        return RedirectBack(buildingId, returnUrl);
    }

    // ═══════════════════════════════════════════════════════════
    // AddApartment — SuperAdmin + Admin (own building)
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Adds the apartment.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires <c>superadmin</c>, or <c>admin</c> for its own building.
    /// </remarks>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> AddApartment(
        string buildingId, string floorId, string owner, string phone, string pin,
        string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        if (string.IsNullOrWhiteSpace(owner) || owner.Trim().Length < 2 ||
            string.IsNullOrWhiteSpace(phone) ||
            string.IsNullOrWhiteSpace(pin) || pin.Length is < 6 or > 12 || !pin.All(char.IsDigit))
        {
            TempData["Error"] = Loc.T("PIN_Must_Be_6_To_12_Digits");
            return RedirectBack(buildingId, returnUrl);
        }

        var aptId = await _service.AddApartmentAsync(buildingId, floorId, owner, phone);

        try
        {
            // Register the resident identity as well; otherwise the apartment never
            // appears in the login contexts (they are built from identity rows only).
            await _residents.CreateAsync(
                buildingId, aptId, owner.Trim(), phone, phone, email: null,
                isPrimary: true, isOwner: true,
                createdBy: User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                initialPin: pin);

            TempData["Message"] = Loc.T("Apartment_Added_Successfully");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex,
                "Resident registration failed for the new apartment {ApartmentId} in building {BuildingId}",
                aptId, buildingId);
            TempData["Error"] = Loc.T("Apartment_Added_Resident_Login_Failed");
        }

        return RedirectBack(buildingId, returnUrl);
    }

    // ═══════════════════════════════════════════════════════════
    // Soft delete / restore — SuperAdmin + Admin (own building)
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Soft-deletes an apartment and revokes its residents' login roles.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> DeleteApartment(string buildingId, string aptId, string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        await _service.DeleteApartmentAsync(buildingId, aptId, actorId);
        await _residents.SetApartmentAccessAsync(buildingId, aptId, true, "Apartment soft-deleted", actorId);

        TempData["Message"] = Loc.T("Apartment_Deleted_Successfully");
        return RedirectBack(buildingId, returnUrl);
    }

    /// <summary>
    /// Restores a soft-deleted apartment and its residents' login roles.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> RestoreApartment(string buildingId, string aptId, string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        await _service.RestoreApartmentAsync(buildingId, aptId);
        await _residents.SetApartmentAccessAsync(buildingId, aptId, false, "Apartment restored", actorId);

        TempData["Message"] = Loc.T("Apartment_Restored_Successfully");
        return RedirectBack(buildingId, returnUrl);
    }

    /// <summary>
    /// Soft-deletes a floor together with its apartments.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> DeleteFloor(string buildingId, string floorId, string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        var building = await _service.GetByIdAsync(buildingId);
        if (building == null) return NotFound();
        var aptIds = building.Apartments.Where(a => a.FloorId == floorId).Select(a => a.Id).ToList();

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        await _service.DeleteFloorAsync(buildingId, floorId, actorId);
        foreach (var aptId in aptIds)
            await _residents.SetApartmentAccessAsync(buildingId, aptId, true, "Floor soft-deleted", actorId);

        TempData["Message"] = Loc.T("Floor_Deleted_Successfully");
        return RedirectBack(buildingId, returnUrl);
    }

    /// <summary>
    /// Restores a soft-deleted floor together with its apartments.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [Authorize(Roles = "superadmin,admin")]
    public async Task<IActionResult> RestoreFloor(string buildingId, string floorId, string? returnUrl = null)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();

        var building = await _service.GetByIdAsync(buildingId);
        if (building == null) return NotFound();
        var aptIds = building.Apartments.Where(a => a.FloorId == floorId).Select(a => a.Id).ToList();

        var actorId = User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
        await _service.RestoreFloorAsync(buildingId, floorId);
        foreach (var aptId in aptIds)
            await _residents.SetApartmentAccessAsync(buildingId, aptId, false, "Floor restored", actorId);

        TempData["Message"] = Loc.T("Floor_Restored_Successfully");
        return RedirectBack(buildingId, returnUrl);
    }

    // ═══════════════════════════════════════════════════════════
    // GenerateQuickQr — SuperAdmin + Admin ✅
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Generates the quick QR.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Requires one of the roles <c>superadmin,admin</c>.
    /// </remarks>
    [PlanFeature("qr_access")]
    [Authorize(Roles = "superadmin,admin")]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateQuickQr(
        string buildingId, string aptId,
        int validityMinutes, bool oneTime, int maxUses,
        [FromServices] QrSecurityService qrSecurity)
    {
        if (!User.IsInRole("superadmin") &&
            !string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal))
            return Forbid();
        if (validityMinutes < 1 || validityMinutes > 1440 || maxUses < 1 || maxUses > 1000)
            return BadRequest(new { success = false, error = "invalid-qr-options" });

        var building = await _service.GetByIdAsync(buildingId);
        if (building == null) return NotFound();

        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        if (apt == null) return NotFound();

        var floor = building.Floors.FirstOrDefault(f => f.Id == apt.FloorId);

        var options = new QuickQrOptions
        {
            BuildingId = buildingId,
            AptId = aptId,
            AptNumber = apt.Number,
            FloorOrder = floor?.Order ?? 0,
            Validity = TimeSpan.FromMinutes(validityMinutes),
            OneTime = oneTime,
            MaxUses = oneTime ? 1 : maxUses
        };

        var token = qrSecurity.GenerateQuickToken(options);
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

    /// <summary>
    /// Returns to the page that submitted the request (for example the apartments screen),
    /// falling back to the building details page. Only local URLs are honored.
    /// </summary>
    private IActionResult RedirectBack(string buildingId, string? returnUrl)
        => !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? Redirect(returnUrl)
            : RedirectToAction("Details", new { id = buildingId });
}
