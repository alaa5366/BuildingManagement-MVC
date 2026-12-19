using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
// AccountController نقطة الدخول الوحيدة للنظام(UnifiedLogin, QuickLogin, SetPin, Logout)
// ============================================================
/// <summary>
/// Handles sign-in for residents, admins and super admins: unified login, account selection, QR quick login, set-PIN links, language-neutral lookups for the login page, and sign-out.
/// </summary>
/// <remarks>
/// Access: anonymous.
/// </remarks>
[AllowAnonymous]
public partial class AccountController : Controller
{
    private enum SignInCookieOutcome
    {
        Success,
        TenantAccessDenied
    }

    private IActionResult TenantAccessDenied() => RedirectToAction(
        "AccessDenied", "Home", new { reason = "BuildingNotAssignedToTenant" });
    private readonly IdentityAccountAuthenticationService _identityAuth;
    private readonly BuildingsService _buildings;
    private readonly LoginThrottle _throttle;
    private readonly TwoFactorService _twoFactor;
    private readonly QrGeneratorService _qrGenerator;
    private readonly TargetQrService _targetQr;
    private readonly SettingsService _settings;
    private readonly ILogger<AccountController> _log;
    private string? ClientIp => HttpContext.Connection.RemoteIpAddress?.ToString();
    // مفتاح قفل موحّد لكل طرق الدخول: الرقم بعد التطبيع (0100.. = +20100.. = 20100..) أو الإيميل
    private static string AcctKey(string? id)
    {
        var s = (id ?? "").Trim();
        if (s.Contains('@')) return "acct:" + s.ToLowerInvariant();
        var p = AuthHelpers.NormalizePhone(s);
        return "acct:" + (string.IsNullOrEmpty(p) ? s.ToLowerInvariant() : p);
    }

    private static string LockedMsg => Loc.T("Too_Many_Failed_Login_Attempts_Try");

    /// <summary>
    /// Initializes a new instance of the <see cref="AccountController"/> class.
    /// </summary>
    public AccountController(
        IdentityAccountAuthenticationService identityAuth,
        BuildingsService buildings,
        LoginThrottle throttle,
        TwoFactorService twoFactor,
        QrGeneratorService qrGenerator,
        TargetQrService targetQr,
        SettingsService settings,
        ILogger<AccountController> logger,
        IConfiguration? configuration = null)
    {
        _identityAuth = identityAuth;
        _buildings = buildings;
        _throttle = throttle;
        _twoFactor = twoFactor;
        _qrGenerator = qrGenerator;
        _targetQr = targetQr;
        _settings = settings;
        _log = logger;
    }

    private sealed class PendingRoleContexts
    {
        public List<AuthResult> Contexts { get; set; } = new();
        public string? ThrottleKey { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
    }

    private static AuthResult CloneAuthResult(
        AuthResult source, string role, List<string> buildingIds, string? apartmentId) => new()
    {
        Success = source.Success,
        Uid = source.Uid,
        Role = role,
        Email = source.Email,
        Name = source.Name,
        Phone = source.Phone,
        UsesTargetIdentity = source.UsesTargetIdentity,
        MustChangePin = source.MustChangePin,
        SecurityStamp = source.SecurityStamp,
        BuildingIds = buildingIds,
        Permissions = source.Permissions.ToList(),
        ApartmentId = apartmentId,
        ApartmentNumber = source.ApartmentNumber
    };

    private sealed class PendingTwoFactorSignIn
    {
        public AuthResult Result { get; set; } = new();
        public string? ThrottleKey { get; set; }
        public DateTimeOffset ExpiresAt { get; set; }
        public bool RequiresEnrollment { get; set; }
    }

    private async Task<IActionResult> CompleteSignInAsync(AuthResult result, string? throttleKey)
    {
        // Credentials have already been verified. Resolve the tenant boundary now so
        // a tenant denial is not misreported as invalid credentials or hidden behind MFA.
        var tenantContext = await _identityAuth.ResolveTenantSignInContextAsync(
            result, HttpContext.RequestAborted);
        if (!tenantContext.Valid)
        {
            _log.LogWarning(
                "Rejecting authenticated sign-in because its building scope has no active tenant membership for account {AccountId}",
                result.Uid);
            return TenantAccessDenied();
        }
        result.TenantId = tenantContext.TenantId;

        var mfaEnabledForAccount = await _twoFactor.IsEnabledAsync(result.Uid!);
        if (AdministratorMfaPolicy.RequiresMfa(result.Role) ||
            ((result.Role is "admin" or "building-admin" or "superadmin" or "tenantbilling") && mfaEnabledForAccount))
        {
            if (!result.UsesTargetIdentity || !Guid.TryParse(result.Uid, out _))
            {
                _log.LogError("Refusing privileged sign-in without a canonical target identity for role {Role}", result.Role);
                TempData["Error"] = Loc.T("Invalid_Login_Details");
                return RedirectToAction(nameof(UnifiedLogin));
            }

            var mfaEnabled = mfaEnabledForAccount;
            HttpContext.Session.Clear();
            var pending = new PendingTwoFactorSignIn
            {
                Result = result,
                ThrottleKey = throttleKey ?? AcctKey(result.Email ?? result.Uid),
                ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(mfaEnabled ? 5 : 10),
                RequiresEnrollment = !mfaEnabled
            };
            HttpContext.Session.SetString("2fa_pending", System.Text.Json.JsonSerializer.Serialize(pending));

            if (!mfaEnabled)
            {
                HttpContext.Session.SetString("2fa_setup_secret", TwoFactorService.CreateSecret());
                HttpContext.Session.SetString(
                    "2fa_setup_expires",
                    pending.ExpiresAt.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
                return RedirectToAction(nameof(TwoFactorSetup));
            }

            return RedirectToAction(nameof(UnifiedLogin));
        }

        if (!string.IsNullOrWhiteSpace(throttleKey)) _throttle.Reset(throttleKey);
        if (await SignInCookieAsync(result) == SignInCookieOutcome.TenantAccessDenied)
            return TenantAccessDenied();
        return RedirectBasedOnRole(result.Role!);
    }

    private async Task ApplyPreferredThemeCookieAsync(AuthResult res)
    {
        try
        {
            if (res.UsesTargetIdentity && Guid.TryParse(res.Uid, out _))
            {
                var theme = await _settings.GetOwnThemeAsync(res.Uid!);
                var value = string.IsNullOrWhiteSpace(theme) ? "green" : theme.Trim().ToLowerInvariant();
                if (value is not ("green" or "light" or "dark" or "ocean")) value = "green";
                Response.Cookies.Append("bm_theme", value, new Microsoft.AspNetCore.Http.CookieOptions
                {
                    Expires = DateTimeOffset.UtcNow.AddYears(1),
                    IsEssential = true,
                    HttpOnly = false,
                    SameSite = SameSiteMode.Lax,
                    Secure = Request.IsHttps
                });
            }
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Failed to apply preferred theme cookie for account {Uid}", res.Uid);
        }
    }

    private async Task<SignInCookieOutcome> SignInCookieAsync(AuthResult res, bool twoFactorVerified = false)
    {
        var tenantContext = await _identityAuth.ResolveTenantSignInContextAsync(res, HttpContext.RequestAborted);
        if (!tenantContext.Valid)
        {
            _log.LogWarning("Rejecting sign-in because the selected building scope has no active tenant membership for account {AccountId}", res.Uid);
            return SignInCookieOutcome.TenantAccessDenied;
        }
        res.TenantId = tenantContext.TenantId;

        HttpContext.Session.Clear();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, res.Uid!),
            new(ClaimTypes.Name, res.Name ?? ""),
            new(ClaimTypes.Email, res.Email ?? ""),
            new(ClaimTypes.Role, res.Role!),
        };
        if (res.TenantId.HasValue)
            claims.Add(new Claim("tenant_id", res.TenantId.Value.ToString("D")));
        if (res.Role == "tenantbilling" && !string.IsNullOrWhiteSpace(res.TenantRole))
            claims.Add(new Claim("tenant_role", res.TenantRole));

        if (res.UsesTargetIdentity)
        {
            claims.Add(new Claim("targetIdentityAccount", "true"));
            claims.Add(new Claim("securityStamp", res.SecurityStamp ?? ""));
        }
        else if (res.Role == "superadmin")
        {
            claims.Add(new Claim("legacySuperAdminSecurityStamp", res.SecurityStamp ?? ""));
        }

        foreach (var bId in res.BuildingIds)
            claims.Add(new Claim("buildingId", bId));

        if (res.ApartmentId != null) claims.Add(new Claim("apartmentId", res.ApartmentId));
        if (res.ApartmentNumber != null) claims.Add(new Claim("apartmentNumber", res.ApartmentNumber.Value.ToString()));

        if (res.Role is "admin" or "superadmin" or "tenantbilling")
        {
            var mfaSatisfied = twoFactorVerified || !AdministratorMfaPolicy.RequiresMfa(res.Role);
            claims.Add(new Claim("twoFactorVerified", mfaSatisfied ? "true" : "false"));
            if (mfaSatisfied)
                claims.Add(new Claim("mfaVerifiedAtUtc", DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture)));
        }

        if (res.Role is "admin" or "superadmin" or "tenantbilling")
        {
            // Permission claims are sourced from persisted grants for both administrator roles.
            // A role name or configured SuperAdmin allow-list never manufactures permissions.
            foreach (var permission in res.Permissions.Distinct(StringComparer.Ordinal))
                claims.Add(new Claim("perm", permission));
        }
        else if (res.Role == "resident")
        {
            foreach (var p in BuildingManagementMvc.Models.AdminPermissions.ResidentBasic)
                claims.Add(new Claim("perm", p));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

        // الأدمن والسوبر أدمن: جلسة 12 ساعة ومش بتتمدد (الساكن زي ما هو: 7 أيام متجددة)
        var props = new AuthenticationProperties();
        if (res.Role == "admin" || res.Role == "superadmin" || res.Role == "tenantbilling")
        {
            props.ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12);
            props.AllowRefresh = false;
        }

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            props);
        await ApplyPreferredThemeCookieAsync(res);
        return SignInCookieOutcome.Success;
    }

    private static string MapError(string? error, string? reason = null) => error switch
    {
        "building-not-found" => Loc.T("The_Building_Does_Not_Exist"),
        "building-required" => Loc.T("Building_Required"),
        "floor-required" => Loc.T("Floor_Required"),
        "floor-not-found" => Loc.T("Floor_Not_Found"),
        "apartment-required" => Loc.T("Apartment_Required"),
        "phone-required" => Loc.T("Phone_Required"),
        "pin-required" => Loc.T("PIN_Required"),
        "apartment-not-found" => Loc.T("The_Apartment_Does_Not_Exist"),
        "no-admin" => Loc.T("No_Admin_Has_Been_Registered_Yet"),
        // رسالة واحدة لكل أخطاء بيانات الدخول (منع كشف الحسابات)
        "wrong-credentials" or "wrong-wa" or "wrong-pin" or "not-in-building"
            => Loc.T("Incorrect_Phone_Number_Or_PIN"),
        "not-superadmin" => Loc.T("This_Email_Is_Not_Authorized_For_2"),
        "pin-not-set" => Loc.T("PIN_Not_Set_Contact_Admin"),
        "account-disabled" => Loc.T("This_Account_Is_Disabled") + (string.IsNullOrWhiteSpace(reason) ? "" : Loc.T("Reason_N", reason)),
        "account-inactive" => Loc.T("This_Account_Is_Inactive"),
        null => Loc.T("An_Unexpected_Error_Occurred"),
        _ => Loc.T("Could_Not_Log_In_2") + error
    };

    // ═══════════════════════════════════════════════════════════
    // AJAX: Get Floors / Apartments
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Gets the floors.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Anonymous access. Rate limited.
    /// </remarks>
    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting("lookup")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetFloors(string buildingId)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            return Json(new List<object>());

        var building = await _buildings.GetByIdAsync(buildingId);
        if (building == null)
            return Json(new List<object>());

        var floors = building.Floors
            .OrderBy(f => f.Order)
            .Select(f => new
            {
                id = f.Id,
                order = f.Order,
                label = Loc.T("Floor_Label_With_Order", f.Label, f.Order)
            })
            .ToList();

        return Json(floors);
    }

    /// <summary>
    /// Gets the apartments.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Anonymous access. Rate limited.
    /// </remarks>
    [HttpGet]
    [AllowAnonymous]
    [EnableRateLimiting("lookup")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> GetApartments(string buildingId, string floorId)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(floorId))
            return Json(new List<object>());

        var building = await _buildings.GetByIdAsync(buildingId);
        if (building == null)
            return Json(new List<object>());

        var apts = building.Apartments
            .Where(a => a.FloorId == floorId && !a.Closed)
            .OrderBy(a => a.Number)
            .Select(a => new
            {
                id = a.Id,
                number = a.Number,
                label = Loc.T("Apartment_N", a.Number)
            })
            .ToList();

        return Json(apts);
    }

    private sealed class QuickLoginContext
    {
        public string? Error { get; init; }
        public QuickTokenPayload? Payload { get; init; }
        public QrApartmentInfo? Apartment { get; init; }
        public TargetResidentAccount? Resident { get; init; }
    }
}
