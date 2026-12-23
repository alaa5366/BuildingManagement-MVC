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

/// <summary>PIN set and change flows.</summary>
public partial class AccountController
{

    private async Task<List<AuthResult>> AuthenticatePhonePinContextsAsync(string identifier, string credential)
    {
        var resident = await _identityAuth.AuthenticateResidentAsync(
            identifier, credential, cancellationToken: HttpContext.RequestAborted);
        var adminContexts = await _identityAuth.AuthenticateAdminContextsAsync(
            identifier, credential, HttpContext.RequestAborted);

        var results = new List<AuthResult>();
        var tenantContexts = await _identityAuth.AuthenticateTenantMembershipContextsAsync(
            identifier, credential, HttpContext.RequestAborted);
        results.AddRange(tenantContexts);
        results.AddRange(adminContexts);
        if (resident?.Success == true)
        {
            var scopes = resident.ResidentScopes.Count > 0
                ? resident.ResidentScopes
                : new List<ResidentLoginScope>
                {
                    new() { BuildingId = resident.BuildingIds.FirstOrDefault() ?? "", ApartmentId = resident.ApartmentId ?? "" }
                };
            foreach (var scope in scopes.Where(scope =>
                !string.IsNullOrWhiteSpace(scope.BuildingId) && !string.IsNullOrWhiteSpace(scope.ApartmentId)))
            {
                results.Add(CloneAuthResult(resident, "resident",
                    new List<string> { scope.BuildingId }, scope.ApartmentId));
            }
        }

        return results
            .GroupBy(RoleContextSelectionService.GetContextId, StringComparer.Ordinal)
            .Select(group => group.First())
            .ToList();
    }

    private IActionResult StartPinChangeChallenge(
        AuthResult result, string identifier, string? buildingId = null,
        string? apartmentId = null, string? pinChangeRole = null)
    {
        HttpContext.Session.Clear();
        HttpContext.Session.SetString("resident_pin_change_account", result.Uid!);
        HttpContext.Session.SetString("resident_pin_change_stamp", result.SecurityStamp ?? "");
        HttpContext.Session.SetString("resident_pin_change_identifier", identifier);
        HttpContext.Session.SetString("resident_pin_change_role", pinChangeRole ?? result.Role ?? "resident");
        if (result.TenantId.HasValue)
            HttpContext.Session.SetString("resident_pin_change_tenant", result.TenantId.Value.ToString("D"));
        if (!string.IsNullOrWhiteSpace(buildingId))
            HttpContext.Session.SetString("resident_pin_change_building", buildingId);
        if (!string.IsNullOrWhiteSpace(apartmentId))
            HttpContext.Session.SetString("resident_pin_change_apartment", apartmentId);
        HttpContext.Session.SetString("resident_pin_change_expires",
            DateTimeOffset.UtcNow.AddMinutes(10).ToUnixTimeSeconds().ToString(
                System.Globalization.CultureInfo.InvariantCulture));
        return RedirectToAction(nameof(ChangePin));
    }

    /// <summary>Changes the PIN for the authenticated account.</summary>
    [HttpGet]
    [AllowAnonymous]
    public IActionResult ChangePin()
    {
        if (!HasValidPinChangeChallenge())
            return RedirectToAction(nameof(UnifiedLogin));
        return View(new ResidentPinChangeVm());
    }

    /// <summary>Changes the PIN for the authenticated account.</summary>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePin(ResidentPinChangeVm vm)
    {
        if (!HasValidPinChangeChallenge())
            return RedirectToAction(nameof(UnifiedLogin));

        if (!ModelState.IsValid ||
            vm.NewPin.Length < 6 || vm.NewPin.Length > 12 ||
            vm.NewPin.Any(character => character < '0' || character > '9') ||
            !string.Equals(vm.NewPin, vm.ConfirmNewPin, StringComparison.Ordinal))
        {
            ViewBag.Error = Loc.T("Choose_New_PIN_And_Confirm");
            return View(vm);
        }

        var accountText = HttpContext.Session.GetString("resident_pin_change_account")!;
        var stamp = HttpContext.Session.GetString("resident_pin_change_stamp")!;
        var identifier = HttpContext.Session.GetString("resident_pin_change_identifier")!;
        var buildingId = HttpContext.Session.GetString("resident_pin_change_building");
        var apartmentId = HttpContext.Session.GetString("resident_pin_change_apartment");
        if (!Guid.TryParse(accountText, out var accountId) ||
            !await _identityAuth.ChangeResidentPinAsync(accountId, stamp, vm.NewPin))
        {
            HttpContext.Session.Clear();
            TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        var pinChangeRole = HttpContext.Session.GetString("resident_pin_change_role") ?? "resident";
        if (pinChangeRole == "multi")
        {
            var contexts = await AuthenticatePhonePinContextsAsync(identifier, vm.NewPin);
            if (contexts.Count == 0 || contexts.Any(result => result.MustChangePin))
            {
                HttpContext.Session.Clear();
                TempData["Error"] = Loc.T("Invalid_Login_Details");
                return RedirectToAction(nameof(UnifiedLogin));
            }
            if (contexts.Count > 1)
                return await StartRoleContextSelectionAsync(contexts, AcctKey(identifier));
            if (contexts.Count == 1)
                return await CompleteSignInAsync(contexts[0], AcctKey(identifier));
        }

        AuthResult? result;
        if (pinChangeRole == "admin")
            result = await _identityAuth.AuthenticateAdminAsync(identifier, vm.NewPin, buildingId, HttpContext.RequestAborted);
        else if (pinChangeRole == "tenantbilling")
        {
            var tenantIdText = HttpContext.Session.GetString("resident_pin_change_tenant");
            var tenantContexts = await _identityAuth.AuthenticateTenantMembershipContextsAsync(identifier, vm.NewPin, HttpContext.RequestAborted);
            result = tenantContexts.SingleOrDefault(item => item.TenantId?.ToString("D") == tenantIdText);
        }
        else
            result = await _identityAuth.AuthenticateResidentAsync(identifier, vm.NewPin, buildingId, apartmentId);
        if (result == null || !result.Success || result.MustChangePin)
        {
            HttpContext.Session.Clear();
            TempData["Error"] = Loc.T("Invalid_Login_Details");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        return await CompleteSignInAsync(result, AcctKey(identifier));
    }

    private bool HasValidPinChangeChallenge()
    {
        var account = HttpContext.Session.GetString("resident_pin_change_account");
        var stamp = HttpContext.Session.GetString("resident_pin_change_stamp");
        var expiresText = HttpContext.Session.GetString("resident_pin_change_expires");
        return !string.IsNullOrWhiteSpace(account) &&
            !string.IsNullOrWhiteSpace(stamp) &&
            long.TryParse(expiresText, out var expires) &&
            expires > DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    }

    // ═══════════════════════════════════════════════════════════
    // رابط تعيين الـ PIN (بيتبعت في رسالة الترحيب بدل الـ PIN نفسه)
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Sets the PIN.
    /// </summary>
    /// <remarks>
    /// HTTP GET. Anonymous access.
    /// </remarks>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> SetPin(string token, [FromServices] QrSecurityService qrSecurity)
    {
        var ctx = await ResolveSetPinAsync(token, qrSecurity);
        if (ctx.Error != null)
        {
            ViewBag.Error = ctx.Error;
            return View("QuickLoginError");
        }

        ViewBag.Token = token;
        ViewBag.AptNumber = ctx.Apartment!.ApartmentNumber;
        ViewBag.BuildingName = ctx.Apartment!.BuildingName;
        return View("SetPin");
    }

    /// <summary>
    /// Sets the PIN.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Anonymous access. Rate limited.
    /// </remarks>
    [HttpPost]
    [AllowAnonymous]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPin(
        string token, string newPin, string confirmPin,
        [FromServices] QrSecurityService qrSecurity)
    {
        var ctx = await ResolveSetPinAsync(token, qrSecurity);
        if (ctx.Error != null)
        {
            ViewBag.Error = ctx.Error;
            return View("QuickLoginError");
        }

        ViewBag.Token = token;
        ViewBag.AptNumber = ctx.Apartment!.ApartmentNumber;
        ViewBag.BuildingName = ctx.Apartment!.BuildingName;

        if (string.IsNullOrEmpty(newPin) || newPin.Length is < 6 or > 12 || !newPin.All(char.IsDigit))
        {
            ViewBag.FormError = Loc.T("PIN_Must_Be_6_To_12_Digits");
            return View("SetPin");
        }

        if (newPin != confirmPin)
        {
            ViewBag.FormError = Loc.T("The_New_PIN_And_Its_Confirmation_2");
            return View("SetPin");
        }

        // استهلاك atomic: الرابط يتستخدم مرة واحدة بس
        if (!await qrSecurity.TryConsumeQuickTokenAsync(ctx.Payload!))
        {
            ViewBag.Error = Loc.T("This_QR_Has_Already_Been_Used");
            return View("QuickLoginError");
        }

        try
        {
            var affectedAccounts = await _identityAuth.ResetApartmentResidentPinsAsync(
                ctx.Payload!.BuildingId, ctx.Payload.AptId, newPin, "setpin-link", HttpContext.RequestAborted);
            if (affectedAccounts == 0)
            {
                ViewBag.Error = "رابط الشقة المشترك لا يغيّر PIN الحسابات الشخصية. اطلب من إدارة العمارة إصدار PIN مستقل من مركز إدارة الحسابات.";
                return View("QuickLoginError");
            }
            _log.LogInformation("[SetPin] PIN set via link for apartment {Apt} in building {B}",
                ctx.Apartment.ApartmentNumber, ctx.Payload.BuildingId);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "[SetPin] failed to set PIN");
            ViewBag.Error = Loc.T("An_Unexpected_Error_Occurred");
            return View("QuickLoginError");
        }

        ViewBag.Done = true;
        return View("SetPin");
    }

    private async Task<QuickLoginContext> ResolveSetPinAsync(string token, QrSecurityService qrSecurity)
    {
        if (string.IsNullOrEmpty(token))
            return new QuickLoginContext { Error = Loc.T("Invalid_Token") };

        var validation = await qrSecurity.ValidateQuickToken(token);
        if (!validation.IsSuccess)
            return new QuickLoginContext { Error = validation.Error };

        var payload = validation.Data!;
        if (!string.Equals(payload.Purpose, "setpin", StringComparison.OrdinalIgnoreCase))
            return new QuickLoginContext { Error = Loc.T("Invalid_Token") };

        var apartment = await _targetQr.GetApartmentAsync(
            payload.BuildingId, payload.AptId, requireActive: true, HttpContext.RequestAborted);
        if (apartment is null)
            return new QuickLoginContext { Error = Loc.T("The_Apartment_Does_Not_Exist") };

        return new QuickLoginContext { Payload = payload, Apartment = apartment };
    }
}
