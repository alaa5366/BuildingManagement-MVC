using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace BuildingManagementMvc.Controllers;

/// <summary>Anonymous customer-facing demonstration request flow.</summary>
[AllowAnonymous]
public sealed class DemoRequestController : Controller
{
    private readonly DemoRequestService _demoRequests;

    /// <summary>Initializes the public demo request controller.</summary>
    public DemoRequestController(DemoRequestService demoRequests)
    {
        _demoRequests = demoRequests;
    }

    /// <summary>Displays the public demonstration request or free-trial form.</summary>
    [HttpGet]
    public IActionResult Index([FromQuery] string? intent, [FromQuery(Name = "utm_source")] string? utmSource, [FromQuery(Name = "utm_medium")] string? utmMedium, [FromQuery(Name = "utm_campaign")] string? utmCampaign)
    {
        var model = new DemoRequestCreateVm
        {
            UtmSource = DemoRequestService.NormalizeTrackingValue(utmSource),
            UtmMedium = DemoRequestService.NormalizeTrackingValue(utmMedium),
            UtmCampaign = DemoRequestService.NormalizeTrackingValue(utmCampaign)
        };
        var isArabic = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar";
        var requestLabel = intent?.Trim().ToLowerInvariant() switch
        {
            "trial" => isArabic ? "طلب تفعيل التجربة المجانية. " : "Free trial activation request. ",
            "starter" => isArabic ? "استفسار عن باقة البداية. " : "Starter plan inquiry. ",
            "growth" => isArabic ? "استفسار عن باقة النمو. " : "Growth plan inquiry. ",
            "pro" => isArabic ? "استفسار عن الباقة الاحترافية. " : "Pro plan inquiry. ",
            "enterprise" => isArabic ? "استفسار عن باقة المؤسسات. " : "Enterprise plan inquiry. ",
            _ => null
        };
        if (requestLabel is not null)
            model.Message = requestLabel;
        return View(model);
    }

    /// <summary>Validates and stores a prospective customer's demonstration request.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("demo-request")]
    public async Task<IActionResult> Index(DemoRequestCreateVm model, CancellationToken cancellationToken)
    {
        // Silently discard submissions that fill the off-screen honeypot field.
        if (!string.IsNullOrWhiteSpace(model.Website))
            return RedirectToAction(nameof(Thanks));

        model = _demoRequests.Normalize(model);

        foreach (var (field, error) in _demoRequests.Validate(model))
            ModelState.AddModelError(field, error);

        if (!ModelState.IsValid)
            return View(model);

        if (!await _demoRequests.SaveAsync(model, cancellationToken))
        {
            ModelState.AddModelError(string.Empty, "We could not submit your request right now. Please try again later.");
            return View(model);
        }

        return RedirectToAction(nameof(Thanks));
    }

    /// <summary>Confirms that a demonstration request was received for review.</summary>
    [HttpGet]
    public IActionResult Thanks() => View();
}
