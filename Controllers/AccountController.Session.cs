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

/// <summary>Sign-out and pending-session cancellation.</summary>
public partial class AccountController
{

    // ═══════════════════════════════════════════════════════════
    // 6. Logout
    // ═══════════════════════════════════════════════════════════
    /// <summary>
    /// Handles the logout form submission of the account screen.
    /// </summary>
    /// <remarks>
    /// HTTP POST. Rate limited.
    /// </remarks>
    [HttpPost]
    [EnableRateLimiting("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("LoginChoice");
    }
}
