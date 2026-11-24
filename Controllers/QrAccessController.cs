using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using BuildingManagementMvc.Services;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  QrAccessController	دخول بـ QR مؤقت (بدون PIN)
// ============================================================
/// <summary>
/// Anonymous entry point for scanning stable apartment/admin QR codes.
/// </summary>
/// <remarks>
/// Access: anonymous.
/// </remarks>
[AllowAnonymous]
public class QrAccessController : Controller
{
    private readonly QrAuthService _qrAuth;
    private readonly IdentityAccountAuthenticationService _identityAuth;
    private readonly QrTokenStoreService _qrStore;
    private readonly TargetQrService _targetQr;

    /// <summary>
    /// Initializes a new instance of the <see cref="QrAccessController"/> class.
    /// </summary>
    public QrAccessController(QrAuthService qrAuth, QrTokenStoreService qrStore, TargetQrService targetQr,
        IdentityAccountAuthenticationService identityAuth)
    {
        _qrAuth = qrAuth; _qrStore = qrStore; _targetQr = targetQr; _identityAuth = identityAuth;
    }

    /// <summary>
    /// Enters the QR access data.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public IActionResult Enter(string token)
    {
        SetNoStoreHeaders();
        var (valid, payload, reason) = _qrAuth.ValidateAccessToken(token);
        if (!valid || payload == null)
        {
            ViewBag.Error = MapReason(reason);
            return View("AccessDenied");
        }

        // GET must remain side-effect free: link-preview bots must not consume a single-use token.
        ViewBag.Token = token;
        return View("AccessConfirm");
    }
    /// <summary>
    /// يؤكد عملية دخول عبر رمز QR ويُسجّلها.
    /// </summary>
    /// <param name="token">بيانات طلب التأكيد.</param>
    /// <returns>نتيجة عملية التأكيد.</returns>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Confirm(string token)
    {
        SetNoStoreHeaders();
        var (valid, payload, reason) = _qrAuth.ValidateAccessToken(token);
        if (!valid || payload == null)
        {
            ViewBag.Error = MapReason(reason);
            return View("AccessDenied");
        }

        // Validate the target apartment before consuming a single-use token.
        // This prevents inactive/deleted apartments from burning a valid QR link.
        var preview = await _qrStore.PreviewTargetAsync(payload.Uid, HttpContext.RequestAborted);
        if (!preview.Allowed || string.IsNullOrWhiteSpace(preview.Bld) || string.IsNullOrWhiteSpace(preview.Apt))
        {
            ViewBag.Error = MapReason(preview.Reason);
            return View("AccessDenied");
        }

        var apartment = await _targetQr.GetApartmentAsync(
            preview.Bld, preview.Apt, requireActive: true, HttpContext.RequestAborted);
        if (apartment is null)
        {
            ViewBag.Error = Loc.T("Could_Not_Determine_The_Apartment");
            return View("AccessDenied");
        }

        // Resolve a real canonical resident account. Never issue a synthetic qr-{ApartmentId}
        // identity: SessionRevalidator requires the target account, security stamp, occupancy
        // and scoped resident grant to remain active after the cookie is issued.
        var resident = await _identityAuth.AuthenticateResidentWithQuickQrAsync(
            apartment.BuildingId, apartment.ApartmentId, requirePinChange: false,
            cancellationToken: HttpContext.RequestAborted);
        if (!resident.Success || !resident.UsesTargetIdentity || resident.Role != "resident" ||
            !Guid.TryParse(resident.Uid, out _) || string.IsNullOrWhiteSpace(resident.SecurityStamp) || resident.MustChangePin)
        {
            ViewBag.Error = Loc.T("Could_Not_Log_In_With_This");
            return View("AccessDenied");
        }
        resident.ApartmentNumber = apartment.ApartmentNumber;

        var tenantContext = await _identityAuth.ResolveTenantSignInContextAsync(
            resident, HttpContext.RequestAborted);
        if (!tenantContext.Valid)
        {
            ViewBag.Error = Loc.T("Could_Not_Log_In_With_This");
            return View("AccessDenied");
        }
        resident.TenantId = tenantContext.TenantId;
        if (!await _identityAuth.IsRoleContextStillAuthorizedAsync(resident, HttpContext.RequestAborted))
        {
            ViewBag.Error = Loc.T("Could_Not_Log_In_With_This");
            return View("AccessDenied");
        }

        // The final compare-and-set remains the authority for one-time use.
        var (allowed, storeReason, bld, apt) = await _qrStore.CheckAndUseTokenAsync(payload.Uid);
        if (!allowed || !string.Equals(bld, apartment.BuildingId, StringComparison.Ordinal) ||
            !string.Equals(apt, apartment.ApartmentId, StringComparison.Ordinal))
        {
            ViewBag.Error = MapReason(storeReason ?? "not-found");
            return View("AccessDenied");
        }

        // Revalidate immediately after token consumption to close the account/occupancy
        // revocation window between the preview and the final one-time use.
        var finalTenantContext = await _identityAuth.ResolveTenantSignInContextAsync(
            resident, HttpContext.RequestAborted);
        if (!finalTenantContext.Valid || finalTenantContext.TenantId != resident.TenantId ||
            !await _identityAuth.IsRoleContextStillAuthorizedAsync(resident, HttpContext.RequestAborted))
        {
            ViewBag.Error = Loc.T("Could_Not_Log_In_With_This");
            return View("AccessDenied");
        }

        HttpContext.Session.Clear();
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, resident.Uid!),
            new(ClaimTypes.Name, resident.Name ?? ""),
            new(ClaimTypes.Email, resident.Email ?? ""),
            new(ClaimTypes.Role, "resident"),
            new("targetIdentityAccount", "true"),
            new("securityStamp", resident.SecurityStamp!),
            new("buildingId", apartment.BuildingId),
            new("apartmentId", apartment.ApartmentId),
            new("apartmentNumber", apartment.ApartmentNumber.ToString())
        };
        if (resident.TenantId.HasValue)
            claims.Add(new Claim("tenant_id", resident.TenantId.Value.ToString("D")));
        foreach (var permission in BuildingManagementMvc.Models.AdminPermissions.ResidentBasic)
            claims.Add(new Claim("perm", permission));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));
        return RedirectToAction("Index", "ResidentHome");
    }

    private void SetNoStoreHeaders()
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
    }

    private static string MapReason(string? reason) => reason switch
    {
        "expired" => Loc.T("The_Link_Has_Expired"),
        "already-used" => Loc.T("This_Link_Has_Already_Been_Used"),
        "not-found" => Loc.T("The_Link_Is_Invalid"),
        "invalid-signature" => Loc.T("The_Link_Is_Invalid"),
        _ => Loc.T("Could_Not_Log_In_With_This")
    };
}
