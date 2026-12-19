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

/// <summary>QR quick-access sign-in.</summary>
public partial class AccountController
{

    // ═══════════════════════════════════════════════════════════
    // Quick Login (QR السريع)
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Shows the confirmation page of a quick-login link. It does not consume the token, so link previews cannot burn it.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Anonymous access.
    /// </remarks>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> QuickLogin(
        string token,
        [FromServices] QrSecurityService qrSecurity)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (string.IsNullOrEmpty(token))
            return RedirectToAction("LoginChoice");

        // âœ… GET مابيستهلكش التوكن — بيعرض صفحة تأكيد بس (معاينة الرابط في واتساب/الأنتي فايروس ماتحرقوش)
        var ctx = await ResolveQuickLoginAsync(token, qrSecurity);
        if (ctx.Error != null)
        {
            ViewBag.Error = ctx.Error;
            return View("QuickLoginError");
        }

        ViewBag.Token = token;
        ViewBag.AptNumber = ctx.Apartment!.ApartmentNumber;
        ViewBag.BuildingName = ctx.Apartment!.BuildingName;
        return View("QuickLoginConfirm");
    }

    /// <summary>
    /// Consumes the quick-login token (atomically) and signs the resident in.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Anonymous access. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    [AllowAnonymous]
    public async Task<IActionResult> QuickLoginConfirm(
        string token,
        [FromServices] QrSecurityService qrSecurity)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        if (string.IsNullOrEmpty(token))
            return RedirectToAction("LoginChoice");

        var ctx = await ResolveQuickLoginAsync(token, qrSecurity);
        if (ctx.Error != null)
        {
            ViewBag.Error = ctx.Error;
            return View("QuickLoginError");
        }

        var payload = ctx.Payload!;
        var apartment = ctx.Apartment!;

        // Consume before resolving the account. A stale token cannot be revived if it
        // was revoked/reissued between the preview GET and this confirmation POST.
        var consumed = await qrSecurity.TryConsumeQuickTokenAsync(payload);
        if (!consumed)
        {
            ViewBag.Error = Loc.T("This_QR_Has_Already_Been_Used");
            return View("QuickLoginError");
        }

        // QR sign-in must use Persons/UserAccounts/ApartmentOccupancies and scoped
        // resident grants only. Never authenticate through the transitional Residents table.
        var isRecovery = string.Equals(payload.Purpose, "recovery", StringComparison.OrdinalIgnoreCase);
        var result = await _identityAuth.AuthenticateResidentWithQuickQrAsync(
            payload.BuildingId, payload.AptId, requirePinChange: isRecovery,
            cancellationToken: HttpContext.RequestAborted);
        if (!result.Success)
        {
            ViewBag.Error = Loc.T("Invalid_Token");
            return View("QuickLoginError");
        }

        result.ApartmentNumber = apartment.ApartmentNumber;
        if (result.MustChangePin)
        {
            if (string.IsNullOrWhiteSpace(result.Phone))
            {
                ViewBag.Error = "تعذر بدء تغيير الرقم السري؛ راجع رقم الهاتف الأساسي المسجل للحساب مع الإدارة.";
                return View("QuickLoginError");
            }
            return StartPinChangeChallenge(result, result.Phone, payload.BuildingId, payload.AptId);
        }

        if (await SignInCookieAsync(result) == SignInCookieOutcome.TenantAccessDenied)
            return TenantAccessDenied();
        _log.LogInformation("[QuickLogin] Target resident account logged in for apartment {Apt}",
            apartment.ApartmentNumber);
        return RedirectToAction("Index", "ResidentHome");
    }

    private async Task<QuickLoginContext> ResolveQuickLoginAsync(string token, QrSecurityService qrSecurity)
    {
        var validation = await qrSecurity.ValidateQuickToken(token);
        if (!validation.IsSuccess)
            return new QuickLoginContext { Error = validation.Error };

        var payload = validation.Data!;

        // توكن تعيين الـ PIN مايعملش دخول
        if (!string.Equals(payload.Purpose, "login", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(payload.Purpose, "recovery", StringComparison.OrdinalIgnoreCase))
            return new QuickLoginContext { Error = Loc.T("Invalid_Token") };

        var apartment = await _targetQr.GetApartmentAsync(
            payload.BuildingId, payload.AptId, requireActive: true, HttpContext.RequestAborted);
        if (apartment is null)
            return new QuickLoginContext { Error = Loc.T("The_Apartment_Does_Not_Exist") };

        var residents = await _targetQr.GetResidentAccountsForApartmentAsync(
            payload.BuildingId, payload.AptId, HttpContext.RequestAborted);
        // Recovery must resolve to the explicitly designated primary target account;
        // it must never fall back to another occupant's identity.
        var resident = string.Equals(payload.Purpose, "recovery", StringComparison.OrdinalIgnoreCase)
            ? residents.FirstOrDefault(item => item.IsPrimary)
            : residents.FirstOrDefault(item => item.IsPrimary) ?? residents.FirstOrDefault();
        if (resident == null)
            return new QuickLoginContext { Error = Loc.T("The_Apartment_Does_Not_Exist") };

        return new QuickLoginContext
        {
            Payload = payload,
            Apartment = apartment,
            Resident = resident
        };
    }
}
