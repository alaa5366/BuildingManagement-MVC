using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Controllers;

/// <summary>Anonymous customer-facing demonstration request flow.</summary>
[AllowAnonymous]
public sealed class DemoRequestController : Controller
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly ILogger<DemoRequestController> _logger;

    /// <summary>Initializes the public demo request controller.</summary>
    public DemoRequestController(
        IDbContextFactory<AppDbContext> dbFactory,
        ILogger<DemoRequestController> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    /// <summary>Displays the public demonstration request or free-trial form.</summary>
    [HttpGet]
    public IActionResult Index([FromQuery] string? intent)
    {
        var model = new DemoRequestCreateVm();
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

        model.Name = (model.Name ?? "").Trim();
        model.Organization = string.IsNullOrWhiteSpace(model.Organization)
            ? (System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar"
                ? "فرد / غير محدد"
                : "Individual / not specified")
            : model.Organization.Trim();
        model.Email = (model.Email ?? "").Trim().ToLowerInvariant();
        model.Phone = string.IsNullOrWhiteSpace(model.Phone) ? null : model.Phone.Trim();
        model.BuildingCountRange = string.IsNullOrWhiteSpace(model.BuildingCountRange) ? null : model.BuildingCountRange.Trim();
        model.Message = string.IsNullOrWhiteSpace(model.Message) ? null : model.Message.Trim();

        if (!model.PrivacyConsent)
            ModelState.AddModelError(nameof(model.PrivacyConsent), "Please confirm the privacy notice before submitting.");
        if (!string.IsNullOrEmpty(model.BuildingCountRange) &&
            model.BuildingCountRange is not ("1" or "2-5" or "6-20" or "21+"))
            ModelState.AddModelError(nameof(model.BuildingCountRange), "Choose one of the listed building-count ranges.");

        if (!ModelState.IsValid)
            return View(model);

        var now = DateTime.UtcNow;
        var request = new DemoRequestEntity
        {
            DemoRequestId = Guid.NewGuid(),
            Name = model.Name,
            Organization = model.Organization,
            Email = model.Email,
            Phone = model.Phone,
            BuildingCountRange = model.BuildingCountRange,
            Message = model.Message,
            Status = DemoRequestStatus.New,
            SubmittedAtUtc = now,
            PrivacyConsentAtUtc = now
        };

        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
            db.DemoRequests.Add(request);
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception)
        {
            _logger.LogError(exception, "Could not save a public demo request.");
            ModelState.AddModelError(string.Empty, "We could not submit your request right now. Please try again later.");
            return View(model);
        }

        return RedirectToAction(nameof(Thanks));
    }

    /// <summary>Confirms that a demonstration request was received for review.</summary>
    [HttpGet]
    public IActionResult Thanks() => View();
}
