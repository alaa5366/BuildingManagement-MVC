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

/// <summary>Unified sign-in and workspace (role context) selection.</summary>
public partial class AccountController
{

    /// <summary>
    /// Signs in the choice.
    /// </summary>
    public IActionResult LoginChoice() => RedirectToAction("UnifiedLogin");

    // ═══════════════════════════════════════════════════════════
    // 1. Resident Login
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Signs in the resident.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> LoginResident()
    {
        ViewBag.Buildings = await _buildings.GetSummariesAsync();
        return View(new ResidentLoginVm());
    }

    /// <summary>
    /// Signs in the resident.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginResident(ResidentLoginVm vm)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        var throttleKey = AcctKey(vm.Phone);
        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        // Authenticate against Persons/UserAccounts/UserCredentials and constrain the
        // resulting occupancy to the exact building/apartment selected by the resident.
        var building = await _buildings.GetByIdAsync(vm.BuildingId);
        var floor = building?.Floors.FirstOrDefault(item => item.Id == vm.FloorId);
        var apartment = building?.Apartments.FirstOrDefault(item =>
            item.Id == vm.AptId && item.FloorId == vm.FloorId);
        var res = building == null || floor == null || apartment == null
            ? AuthResult.Fail("wrong-credentials")
            : await _identityAuth.AuthenticateResidentAsync(
                vm.Phone, vm.Pin, vm.BuildingId, vm.AptId);

        if (res == null || !res.Success ||
            !string.Equals(res.Role, "resident", StringComparison.Ordinal) ||
            !res.BuildingIds.Contains(vm.BuildingId, StringComparer.Ordinal) ||
            !string.Equals(res.ApartmentId, vm.AptId, StringComparison.Ordinal))
        {
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = Loc.T("Invalid_Login_Details");
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        _throttle.Reset(throttleKey);
        if (res.MustChangePin)
            return StartPinChangeChallenge(res, vm.Phone, vm.BuildingId, vm.AptId);
        if (await SignInCookieAsync(res) == SignInCookieOutcome.TenantAccessDenied)
            return TenantAccessDenied();
        return RedirectToAction("Index", "ResidentHome");
    }

    // ═══════════════════════════════════════════════════════════
    // 2. Admin Login
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Signs in the admin.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> LoginAdmin()
    {
        ViewBag.Buildings = await _buildings.GetSummariesAsync();
        return View(new AdminLoginVm());
    }

    /// <summary>
    /// Signs in the admin.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginAdmin(AdminLoginVm vm)
    {
        if (!ModelState.IsValid)
        {
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        var throttleKey = AcctKey(vm.Phone);
        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        var res = await _identityAuth.AuthenticateAdminAsync(vm.Phone, vm.Pin, vm.BuildingId)
            ?? AuthResult.Fail("wrong-credentials");

        if (!res.Success)
        {
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = MapError(res.Error, res.Reason);
            ViewBag.Buildings = await _buildings.GetSummariesAsync();
            return View(vm);
        }

        if (res.UsesTargetIdentity && res.MustChangePin)
            return StartPinChangeChallenge(res, vm.Phone, vm.BuildingId);

        return await CompleteSignInAsync(res, throttleKey);
    }

    // ═══════════════════════════════════════════════════════════
    // 3. SuperAdmin Login
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Signs in the super admin.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public IActionResult LoginSuperAdmin() => View(new SuperAdminLoginVm());

    /// <summary>
    /// Signs in the super admin.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> LoginSuperAdmin(SuperAdminLoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var throttleKey = AcctKey(vm.Email);
        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            return View(vm);
        }

        var res = await _identityAuth.AuthenticateSuperAdminAsync(vm.Email, vm.Password);

        if (!res.Success)
        {
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = MapError(res.Error, res.Reason);
            return View(vm);
        }

        return await CompleteSignInAsync(res, throttleKey);
    }

    // ═══════════════════════════════════════════════════════════
    // 4. Unified Login
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Shows the unified login page: one form for an e-mail or phone number plus a password or PIN.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public IActionResult UnifiedLogin(string? returnUrl = null)
    {
        var pending = GetPendingTwoFactorSignIn();
        if (pending?.RequiresEnrollment == true)
            return RedirectToAction(nameof(TwoFactorSetup));

        ViewBag.ReturnUrl = returnUrl;
        ViewBag.Error = TempData["Error"];
        ViewBag.TwoFactorStep = pending != null;
        return View(new UnifiedLoginVm());
    }

    /// <summary>
    /// Authenticates the submitted identifier and credential. Signs the user in directly, or redirects to account selection when several accounts match.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnifiedLogin(UnifiedLoginVm vm)
    {
        // Once primary credentials have been accepted, every POST in this session must
        // complete the pending second factor; it cannot fall back to primary login.
        var pendingSignIn = GetPendingTwoFactorSignIn();
        if (pendingSignIn != null)
            return pendingSignIn.RequiresEnrollment
                ? RedirectToAction(nameof(TwoFactorSetup))
                : await CompleteTwoFactorVerificationAsync(vm.TwoFactorCode);

        if (!ModelState.IsValid) return View(vm);

        var identifier = vm.Identifier.Trim();
        // Credentials are opaque secrets: never trim or normalize passwords/PINs.
        var credential = vm.Credential;

        var throttleKey = AcctKey(identifier);
        if (_throttle.IsLocked(throttleKey, ClientIp))
        {
            ViewBag.Error = LockedMsg;
            return View(vm);
        }

        // Allow-listed SuperAdmin accounts authenticate exclusively against the target identity schema.
        if (SuperAdminIdentityPolicy.IsEmailAllowed(identifier))
        {
            var superAdminResult = await _identityAuth.AuthenticateSuperAdminAsync(identifier, credential);
            if (!superAdminResult.Success)
            {
                _throttle.RegisterFailure(throttleKey, ClientIp);
                ViewBag.Error = Loc.T("Invalid_Login_Details");
                return View(vm);
            }

            return await CompleteSignInAsync(superAdminResult, throttleKey);
        }

        var authenticatedContexts = await AuthenticatePhonePinContextsAsync(identifier, credential);
        if (authenticatedContexts.Count == 0)
        {
            _throttle.RegisterFailure(throttleKey, ClientIp);
            ViewBag.Error = Loc.T("Invalid_Login_Details");
            return View(vm);
        }

        _throttle.Reset(throttleKey);

        // Show every authorized role/scope first. A mandatory PIN change is still
        // enforced, but only after the user chooses the exact workspace to enter.
        if (authenticatedContexts.Count > 1)
            return await StartRoleContextSelectionAsync(authenticatedContexts, throttleKey);

        if (authenticatedContexts[0].MustChangePin)
        {
            var pinChangeResult = authenticatedContexts[0];
            return StartPinChangeChallenge(
                pinChangeResult,
                identifier,
                pinChangeResult.BuildingIds.SingleOrDefault(),
                pinChangeResult.Role == "resident" ? pinChangeResult.ApartmentId : null,
                pinChangeResult.Role);
        }

        return await CompleteSignInAsync(authenticatedContexts[0], throttleKey);
    }

    // ═══════════════════════════════════════════════════════════
    // 5. ChooseContext
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Shows the account selection page for the accounts found by the unified login.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public IActionResult ChooseContext(string token)
    {
        var (contexts, fullName, _) = GetContextsFromSession(token);

        if (contexts == null)
        {
            TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
            return RedirectToAction("UnifiedLogin");
        }

        var vm = new ChooseContextVm
        {
            FullName = fullName ?? Loc.T("User"),
            Contexts = contexts,
            SessionToken = token
        };

        return View("LoginChoice", vm);
    }

    /// <summary>
    /// Signs in with the account the user selected on the account selection page.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChooseContext(string sessionToken, string contextId)
    {
        var (contexts, _, throttleKey) = GetContextsFromSession(sessionToken);

        if (contexts == null)
        {
            TempData["Error"] = Loc.T("The_Session_Has_Expired");
            return RedirectToAction("UnifiedLogin");
        }

        var selected = contexts.FirstOrDefault(c => c.Id == contextId);
        if (selected == null)
        {
            TempData["Error"] = Loc.T("The_Selected_Context_Does_Not_Exist");
            return RedirectToAction("ChooseContext", new { token = sessionToken });
        }

        // Legacy account-context tokens are never used to issue a target-identity session.
        HttpContext.Session.Remove("ctx_" + sessionToken);
        TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
        return RedirectToAction(nameof(UnifiedLogin));
    }

    /// <summary>Displays the short-lived, session-bound role and scope choices after successful phone/PIN authentication.</summary>
    [HttpGet]
    public async Task<IActionResult> SelectRoleContext()
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";
        Response.Headers["Referrer-Policy"] = "no-referrer";
        var token = HttpContext.Session.GetString("role_ctx_token") ?? "";
        var pending = GetPendingRoleContexts(token);
        if (pending == null)
        {
            TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        ViewBag.MustChangePin = pending.Contexts.Any(result => result.MustChangePin);
        var vm = new RoleContextSelectionVm
        {
            FullName = pending.Contexts.FirstOrDefault()?.Name ?? Loc.T("User"),
            SessionToken = token,
            Contexts = await BuildRoleContextOptionsAsync(pending.Contexts)
        };
        return View(vm);
    }

    /// <summary>Completes sign-in for the selected role and scope after rechecking its current authorization.</summary>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SelectRoleContext(string sessionToken, string contextId)
    {
        var pending = GetPendingRoleContexts(sessionToken);
        if (pending == null)
        {
            TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        var selected = pending.Contexts.FirstOrDefault(result =>
            string.Equals(GetRoleContextId(result), contextId, StringComparison.Ordinal));
        if (selected == null)
        {
            TempData["Error"] = Loc.T("The_Selected_Context_Does_Not_Exist");
            return RedirectToAction(nameof(SelectRoleContext));
        }

        if (!await _identityAuth.IsRoleContextStillAuthorizedAsync(selected, HttpContext.RequestAborted))
        {
            HttpContext.Session.Remove("role_ctx_" + sessionToken);
            TempData["Error"] = Loc.T("Invalid_Login_Details");
            return RedirectToAction(nameof(UnifiedLogin));
        }

        // The primary PIN has already been verified. If this account requires
        // PIN rotation, bind the challenge to the selected role and exact scope.
        // This prevents the change-PIN flow from collapsing a multi-scope account
        // into an arbitrary resident/admin context.
        if (selected.MustChangePin)
        {
            var buildingId = selected.BuildingIds.SingleOrDefault();
            if (string.IsNullOrWhiteSpace(selected.Phone) || (string.IsNullOrWhiteSpace(buildingId) && selected.Role != "tenantbilling"))
            {
                HttpContext.Session.Remove("role_ctx_" + sessionToken);
                TempData["Error"] = Loc.T("The_Session_Has_Expired_Please_Try");
                return RedirectToAction(nameof(UnifiedLogin));
            }

            return StartPinChangeChallenge(
                selected,
                selected.Phone,
                buildingId,
                selected.Role == "resident" ? selected.ApartmentId : null,
                selected.Role);
        }

        HttpContext.Session.Remove("role_ctx_" + sessionToken);
        HttpContext.Session.Remove("role_ctx_token");
        return await CompleteSignInAsync(selected, pending.ThrottleKey);
    }

    private async Task<IActionResult> StartRoleContextSelectionAsync(
        List<AuthResult> contexts, string throttleKey)
    {
        var token = Guid.NewGuid().ToString("N");
        var pending = new PendingRoleContexts
        {
            Contexts = contexts,
            ThrottleKey = throttleKey,
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
        };
        HttpContext.Session.Clear();
        HttpContext.Session.SetString("role_ctx_token", token);
        HttpContext.Session.SetString(
            "role_ctx_" + token, System.Text.Json.JsonSerializer.Serialize(pending));
        return RedirectToAction(nameof(SelectRoleContext));
    }

    private PendingRoleContexts? GetPendingRoleContexts(string token)
    {
        if (!Guid.TryParseExact(token, "N", out _) ||
            !string.Equals(HttpContext.Session.GetString("role_ctx_token"), token, StringComparison.Ordinal))
            return null;
        var json = HttpContext.Session.GetString("role_ctx_" + token);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var pending = System.Text.Json.JsonSerializer.Deserialize<PendingRoleContexts>(json);
            if (pending == null || pending.ExpiresAt <= DateTimeOffset.UtcNow ||
                pending.Contexts.Count < 2 || pending.Contexts.Any(result =>
                    !result.Success || !result.UsesTargetIdentity || result.Uid == null))
            {
                HttpContext.Session.Remove("role_ctx_" + token);
                return null;
            }
            return pending;
        }
        catch (System.Text.Json.JsonException)
        {
            HttpContext.Session.Remove("role_ctx_" + token);
            return null;
        }
    }

    private static string GetRoleContextId(AuthResult result) =>
        result.Role == "tenantbilling"
            ? "tenantbilling:" + result.TenantId?.ToString("D")
            : result.Role == "resident"
            ? "resident:" + (result.BuildingIds.FirstOrDefault() ?? "") + ":" + (result.ApartmentId ?? "")
            : result.Role == "admin"
                ? "admin:" + (result.Uid ?? "") + ":" + (result.BuildingIds.FirstOrDefault() ?? "")
                : result.Role ?? "";

    private async Task<List<RoleContextOptionVm>> BuildRoleContextOptionsAsync(List<AuthResult> contexts)
    {
        var options = new List<RoleContextOptionVm>();
        foreach (var context in contexts)
        {
            if (context.Role == "resident")
            {
                var buildingId = context.BuildingIds.FirstOrDefault() ?? "";
                var building = await _buildings.GetByIdAsync(buildingId);
                var apartment = building?.Apartments.FirstOrDefault(item => item.Id == context.ApartmentId);
                var buildingLabel = building == null
                    ? Loc.T("Building")
                    : $"{building.Name} ({building.BuildingNumber})";
                var apartmentLabel = apartment == null
                    ? context.ApartmentId ?? ""
                    : Loc.T("Apartment_N", apartment.Number);
                options.Add(new RoleContextOptionVm
                {
                    Id = GetRoleContextId(context),
                    Role = "resident",
                    GroupTitle = buildingLabel,
                    Title = apartmentLabel,
                    Description = "دخول الساكن لهذه الشقة"
                });
            }
            else if (context.Role == "admin")
            {
                var buildingId = context.BuildingIds.SingleOrDefault();
                if (string.IsNullOrWhiteSpace(buildingId)) continue;
                var building = await _buildings.GetByIdAsync(buildingId);
                var buildingLabel = building == null
                    ? Loc.T("Building")
                    : $"{building.Name} ({building.BuildingNumber})";
                options.Add(new RoleContextOptionVm
                {
                    Id = GetRoleContextId(context),
                    Role = "admin",
                    GroupTitle = buildingLabel,
                    Title = "مدير العمارة",
                    Description = $"إدارة وصلاحيات عمارة {buildingLabel}"
                });
            }
            else if (context.Role == "tenantbilling")
            {
                options.Add(new RoleContextOptionVm
                {
                    Id = GetRoleContextId(context),
                    Role = "tenantbilling",
                    GroupTitle = context.TenantName ?? "Tenant account",
                    Title = context.TenantRole ?? "Tenant member",
                    Description = "Tenant subscription and billing workspace"
                });
            }
        }
        return options;
    }

    // ═══════════════════════════════════════════════════════════
    // Helpers
    // ═══════════════════════════════════════════════════════════
    private string StoreContextsInSession(List<UserContext> contexts, string fullName, string throttleKey)
    {
        var token = Guid.NewGuid().ToString("N");
        var data = System.Text.Json.JsonSerializer.Serialize(new
        {
            Contexts = contexts,
            FullName = fullName,
            ThrottleKey = throttleKey
        });
        HttpContext.Session.SetString("ctx_" + token, data);
        return token;
    }

    private (List<UserContext>?, string?, string?) GetContextsFromSession(string token)
    {
        var json = HttpContext.Session.GetString("ctx_" + token);
        if (string.IsNullOrEmpty(json)) return (null, null, null);

        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;

            var contextsJson = root.GetProperty("Contexts").GetRawText();
            var contexts = System.Text.Json.JsonSerializer.Deserialize<List<UserContext>>(contextsJson);

            var fullName = root.TryGetProperty("FullName", out var fn) ? fn.GetString() : null;
            var throttleKey = root.TryGetProperty("ThrottleKey", out var tk) ? tk.GetString() : null;

            return (contexts, fullName, throttleKey);
        }
        catch
        {
            return (null, null, null);
        }
    }
    private IActionResult RedirectBasedOnRole(string role) => role switch
    {
        "superadmin" => RedirectToAction("Index", "SuperAdminHome"),
        "admin" => RedirectToAction("Index", "AdminHome"),
        "resident" => RedirectToAction("Index", "ResidentHome"),
        "tenantbilling" => RedirectToAction("Index", "TenantBilling"),
        _ => RedirectToAction("UnifiedLogin")
    };
}
