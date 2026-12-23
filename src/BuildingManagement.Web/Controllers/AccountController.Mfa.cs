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

/// <summary>Two-factor challenge, setup, verification and recovery flows.</summary>
public partial class AccountController
{

    private IActionResult? EnsureAdministratorTwoFactorAccess()
    {
        if (User.Identity?.IsAuthenticated != true) return Challenge();
        if (!User.IsInRole("admin") && !User.IsInRole("building-admin") && !User.IsInRole("superadmin") && !User.IsInRole("tenantbilling")) return Forbid();
        if (User.HasClaim("impersonated", "true")) return Forbid();
        return null;
    }

    private PendingTwoFactorSignIn? GetPendingTwoFactorSignIn()
    {
        var json = HttpContext.Session.GetString("2fa_pending");
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var pending = System.Text.Json.JsonSerializer.Deserialize<PendingTwoFactorSignIn>(json);
            if (pending == null || pending.ExpiresAt <= DateTimeOffset.UtcNow)
            {
                ClearPendingTwoFactorState();
                return null;
            }
            return pending;
        }
        catch (System.Text.Json.JsonException)
        {
            ClearPendingTwoFactorState();
            return null;
        }
    }

    /// <summary>Legacy route retained for compatibility; the challenge is rendered by UnifiedLogin.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult VerifyTwoFactor() => RedirectToAction(nameof(UnifiedLogin));

    /// <summary>Legacy POST route retained for compatibility with the unified login challenge.</summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> VerifyTwoFactor(TwoFactorVerifyVm vm)
        => CompleteTwoFactorVerificationAsync(vm.Code);

    /// <summary>Clears an unfinished second-factor challenge and returns to the normal login form.</summary>
    [HttpPost]
    [AllowAnonymous]
    [ValidateAntiForgeryToken]
    public IActionResult CancelTwoFactor()
    {
        HttpContext.Session.Remove("2fa_pending");
        HttpContext.Session.Remove("2fa_setup_secret");
        HttpContext.Session.Remove("2fa_setup_expires");
        return RedirectToAction(nameof(UnifiedLogin));
    }

    private async Task<IActionResult> CompleteTwoFactorVerificationAsync(string? code)
    {
        var pending = GetPendingTwoFactorSignIn();
        if (pending == null) return RedirectToAction(nameof(UnifiedLogin));
        if (pending.RequiresEnrollment) return RedirectToAction(nameof(TwoFactorSetup));

        var throttleKey = pending.ThrottleKey ?? AcctKey(pending.Result.Email ?? pending.Result.Uid);
        ViewBag.TwoFactorStep = true;

        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            return View("UnifiedLogin", new UnifiedLoginVm());
        }

        if (string.IsNullOrWhiteSpace(code)
            || !await _twoFactor.VerifyAndConsumeAsync(pending.Result.Uid!, code.Trim()))
        {
            _log.LogWarning("Two-factor verification failed for account {Uid}", pending.Result.Uid);
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = Loc.T("Mfa_Invalid_Code_Try_Again");
            return View("UnifiedLogin", new UnifiedLoginVm());
        }

        if (pending.Result.UsesTargetIdentity &&
            (pending.Result.Role is "admin" or "resident" or "superadmin" or "tenantbilling") &&
            !await _identityAuth.IsRoleContextStillAuthorizedAsync(pending.Result, HttpContext.RequestAborted))
        {
            HttpContext.Session.Remove("2fa_pending");
            TempData["Error"] = Loc.T("Invalid_Login_Details");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        _log.LogInformation("Two-factor verification succeeded for account {Uid}", pending.Result.Uid);
        HttpContext.Session.Remove("2fa_pending");
        _throttle.Reset(throttleKey);
        if (await SignInCookieAsync(pending.Result, twoFactorVerified: true) == SignInCookieOutcome.TenantAccessDenied)
        {
            ClearPendingTwoFactorState();
            return TenantAccessDenied();
        }
        return RedirectBasedOnRole(pending.Result.Role!);
    }

    /// <summary>Displays two-factor authentication settings for the signed-in administrator.</summary>
    [HttpGet]
    public IActionResult TwoFactorSettings()
    {
        var access = EnsureAdministratorTwoFactorAccess();
        if (access != null) return access;
        return RedirectToAction("Own", "Settings");
    }

    /// <summary>Starts a time-limited two-factor setup session and generates a new authenticator secret.</summary>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BeginTwoFactorSetup()
    {
        var access = EnsureAdministratorTwoFactorAccess();
        if (access != null) return access;
        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier)!;
        if (await _twoFactor.IsEnabledAsync(uid))
        {
            TempData["Error"] = "Two-factor authentication is already enabled.";
            return RedirectToAction("Own", "Settings");
        }
        HttpContext.Session.SetString("2fa_setup_secret", TwoFactorService.CreateSecret());
        HttpContext.Session.SetString("2fa_setup_expires", DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds().ToString());
        return RedirectToAction(nameof(TwoFactorSetup));
    }

    /// <summary>Displays the authenticator provisioning details for the current setup session.</summary>
    [HttpGet]
    public async Task<IActionResult> TwoFactorSetup()
    {
        var pending = GetPendingTwoFactorSignIn();
        if (pending?.RequiresEnrollment == true)
        {
            var secret = HttpContext.Session.GetString("2fa_setup_secret");
            var expiresText = HttpContext.Session.GetString("2fa_setup_expires");
            if (!AdministratorMfaPolicy.RequiresMfa(pending.Result.Role) ||
                !pending.Result.UsesTargetIdentity ||
                string.IsNullOrWhiteSpace(secret) ||
                !long.TryParse(expiresText, out var expires) ||
                expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
            {
                ClearPendingTwoFactorState();
                TempData["Error"] = Loc.T("Mfa_Enrollment_Expired_Sign_In_Again");
                return RedirectToAction(nameof(UnifiedLogin));
            }

            if (!await _identityAuth.IsRoleContextStillAuthorizedAsync(pending.Result, HttpContext.RequestAborted))
            {
                ClearPendingTwoFactorState();
                TempData["Error"] = Loc.T("Invalid_Login_Details");
                return RedirectToAction(nameof(UnifiedLogin));
            }

            return RenderTwoFactorSetup(secret, pending.Result.Email ?? pending.Result.Name ?? "administrator", mandatory: true);
        }

        var access = EnsureAdministratorTwoFactorAccess();
        if (access != null) return access;
        var setupSecret = HttpContext.Session.GetString("2fa_setup_secret");
        var setupExpiresText = HttpContext.Session.GetString("2fa_setup_expires");
        if (string.IsNullOrWhiteSpace(setupSecret)
            || !long.TryParse(setupExpiresText, out var setupExpires)
            || setupExpires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            HttpContext.Session.Remove("2fa_setup_secret");
            HttpContext.Session.Remove("2fa_setup_expires");
            return RedirectToAction("Own", "Settings");
        }

        var account = User.FindFirstValue(ClaimTypes.Email);
        if (string.IsNullOrWhiteSpace(account)) account = User.FindFirstValue(ClaimTypes.Name) ?? "administrator";
        return RenderTwoFactorSetup(setupSecret, account, mandatory: false);
    }

    private IActionResult RenderTwoFactorSetup(string secret, string account, bool mandatory, TwoFactorVerifyVm? model = null)
    {
        var uri = TwoFactorService.CreateProvisioningUri(secret, account);
        ViewBag.Secret = secret;
        ViewBag.QrDataUri = "data:image/png;base64," + Convert.ToBase64String(_qrGenerator.GeneratePng(uri));
        ViewBag.MandatoryEnrollment = mandatory;
        return View("TwoFactorSetup", model ?? new TwoFactorVerifyVm());
    }

    private void ClearPendingTwoFactorState()
    {
        HttpContext.Session.Remove("2fa_pending");
        HttpContext.Session.Remove("2fa_setup_secret");
        HttpContext.Session.Remove("2fa_setup_expires");
    }

    private async Task<IActionResult> CompleteMandatoryTwoFactorEnrollmentAsync(TwoFactorVerifyVm vm)
    {
        var pending = GetPendingTwoFactorSignIn();
        var secret = HttpContext.Session.GetString("2fa_setup_secret");
        var expiresText = HttpContext.Session.GetString("2fa_setup_expires");
        if (pending?.RequiresEnrollment != true ||
            string.IsNullOrWhiteSpace(secret) ||
            !long.TryParse(expiresText, out var expires) ||
            expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            ClearPendingTwoFactorState();
            TempData["Error"] = Loc.T("Mfa_Enrollment_Expired_Sign_In_Again");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        if (!AdministratorMfaPolicy.RequiresMfa(pending.Result.Role) ||
            !pending.Result.UsesTargetIdentity ||
            !await _identityAuth.IsRoleContextStillAuthorizedAsync(pending.Result, HttpContext.RequestAborted))
        {
            ClearPendingTwoFactorState();
            TempData["Error"] = Loc.T("Invalid_Login_Details");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        var throttleKey = pending.ThrottleKey ?? AcctKey(pending.Result.Email ?? pending.Result.Uid);
        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            return RenderTwoFactorSetup(secret, pending.Result.Email ?? pending.Result.Name ?? "administrator", mandatory: true, vm);
        }

        var codes = await _twoFactor.EnableAsync(pending.Result.Uid!, secret, vm.Code, HttpContext.RequestAborted);
        if (codes == null)
        {
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = Loc.T("Mfa_Invalid_Code_Try_Again");
            return RenderTwoFactorSetup(secret, pending.Result.Email ?? pending.Result.Name ?? "administrator", mandatory: true, vm);
        }

        _throttle.Reset(throttleKey);
        TempData["TwoFactorRecoveryCodes"] = System.Text.Json.JsonSerializer.Serialize(codes);
        if (await SignInCookieAsync(pending.Result, twoFactorVerified: true) == SignInCookieOutcome.TenantAccessDenied)
        {
            ClearPendingTwoFactorState();
            return TenantAccessDenied();
        }
        return RedirectToAction(nameof(TwoFactorRecoveryCodes));
    }

    /// <summary>Validates the first authenticator code and enables two-factor authentication.</summary>
    /// <param name="vm">The verification code submitted by the administrator.</param>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EnableTwoFactor(TwoFactorVerifyVm vm)
    {
        if (GetPendingTwoFactorSignIn()?.RequiresEnrollment == true)
            return await CompleteMandatoryTwoFactorEnrollmentAsync(vm);

        var access = EnsureAdministratorTwoFactorAccess();
        if (access != null) return access;
        var secret = HttpContext.Session.GetString("2fa_setup_secret");
        var expiresText = HttpContext.Session.GetString("2fa_setup_expires");
        if (string.IsNullOrWhiteSpace(secret)
            || !long.TryParse(expiresText, out var expires)
            || expires <= DateTimeOffset.UtcNow.ToUnixTimeSeconds())
        {
            TempData["Error"] = "The setup session has expired. Start again.";
            return RedirectToAction("Own", "Settings");
        }

        var codes = await _twoFactor.EnableAsync(User.FindFirstValue(ClaimTypes.NameIdentifier)!, secret, vm.Code);
        if (codes == null)
        {
            ViewBag.Error = Loc.T("Mfa_Invalid_Code_Try_Again");
            var uri = TwoFactorService.CreateProvisioningUri(secret, User.FindFirstValue(ClaimTypes.Email) ?? "administrator");
            ViewBag.Secret = secret;
            ViewBag.QrDataUri = "data:image/png;base64," + Convert.ToBase64String(_qrGenerator.GeneratePng(uri));
            return View("TwoFactorSetup", vm);
        }

        HttpContext.Session.Remove("2fa_setup_secret");
        HttpContext.Session.Remove("2fa_setup_expires");
        await RefreshTwoFactorVerifiedCookieAsync();
        TempData["TwoFactorRecoveryCodes"] = System.Text.Json.JsonSerializer.Serialize(codes);
        return RedirectToAction(nameof(TwoFactorRecoveryCodes));
    }

    /// <summary>Displays the one-time recovery codes generated when two-factor authentication was enabled.</summary>
    [HttpGet]
    public IActionResult TwoFactorRecoveryCodes()
    {
        var access = EnsureAdministratorTwoFactorAccess();
        if (access != null) return access;
        var json = TempData["TwoFactorRecoveryCodes"] as string;
        if (string.IsNullOrWhiteSpace(json)) return RedirectToAction("Own", "Settings");
        try
        {
            ViewBag.Codes = System.Text.Json.JsonSerializer.Deserialize<List<string>>(json) ?? new List<string>();
            return View();
        }
        catch (System.Text.Json.JsonException)
        {
            return RedirectToAction("Own", "Settings");
        }
    }

    /// <summary>Disables two-factor authentication after validating a current authenticator or recovery code.</summary>
    /// <param name="vm">The verification code submitted by the administrator.</param>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DisableTwoFactor(TwoFactorVerifyVm vm)
    {
        // The cookie stores only the selected sign-in role; active database assignments are authoritative.
        if (User.Identity?.IsAuthenticated != true || User.HasClaim("impersonated", "true") ||
            (!User.IsInRole("admin") && !User.IsInRole("building-admin")))
            return Forbid();

        var uid = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(uid) || !await _twoFactor.CanDisableOptionalMfaAsync(uid, HttpContext.RequestAborted))
            return Forbid();
        if (string.IsNullOrWhiteSpace(vm.Code))
        {
            TempData["Error"] = Loc.T("Mfa_Invalid_Code_Try_Again");
            return RedirectToAction("Own", "Settings");
        }
        // DisableAsync validates and consumes the code in the same transaction
        // that disables MFA, preventing replay and verification/disable races.
        if (!await _twoFactor.DisableAsync(uid, vm.Code, HttpContext.RequestAborted))
        {
            TempData["Error"] = Loc.T("Mfa_Invalid_Code_Try_Again");
            return RedirectToAction("Own", "Settings");
        }
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Message"] = "Two-factor authentication has been disabled. Please sign in again.";
        return RedirectToAction("UnifiedLogin");
    }

    private async Task RefreshTwoFactorVerifiedCookieAsync()
    {
        var claims = User.Claims
            .Where(c => c.Type is not ("twoFactorVerified" or "mfaVerifiedAtUtc"))
            .ToList();
        claims.Add(new Claim("twoFactorVerified", "true"));
        claims.Add(new Claim(
            "mfaVerifiedAtUtc",
            DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture)));

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var properties = new AuthenticationProperties
        {
            ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12),
            AllowRefresh = false
        };
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            new ClaimsPrincipal(identity),
            properties);
    }
}
