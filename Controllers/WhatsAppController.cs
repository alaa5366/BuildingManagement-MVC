using BuildingManagementMvc.Attributes;
using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BuildingManagementMvc.Services;

namespace BuildingManagementMvc.Controllers;

/// <summary>WhatsAppController coordinates the corresponding application functionality.</summary>
[Authorize(Roles = "admin")]
[BuildingManagementMvc.Attributes.PlanFeature("whatsapp")]
[AdminPermission("integration.whatsapp.send")]
public class WhatsAppController : Controller
{
    private readonly TargetWhatsAppService _whatsApp;
    private readonly TargetNotificationsService _notifications;
    private readonly IAuditLogger _auditLogger;

    public WhatsAppController(
        TargetWhatsAppService whatsApp,
        TargetNotificationsService notifications,
        IAuditLogger auditLogger)
    {
        _whatsApp = whatsApp;
        _notifications = notifications;
        _auditLogger = auditLogger;
    }

    private string BuildingId => User.FindFirstValue("buildingId")!;

    /// <summary>
    /// Strips the trailing " (Parameter 'name')" suffix that .NET argument validation appends,
    /// so the user sees only the message text.
    /// </summary>
    private static string UserFacingArgumentMessage(ArgumentException ex)
    {
        const string parameterSuffix = " (Parameter '";
        var index = ex.Message.IndexOf(parameterSuffix, StringComparison.Ordinal);
        return index < 0 ? ex.Message : ex.Message[..index];
    }

    /// <summary>Displays the current records and associated management actions.</summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var model = await _whatsApp.GetIndexAsync(BuildingId, HttpContext.RequestAborted);
        if (model is null) return NotFound();
        ViewBag.Templates = WhatsAppTemplateService.Templates;
        return View(model);
    }

    /// <summary>Handles the SaveTemplate operation.</summary>
    [HttpPost, AdminPermission("integration.whatsapp.configure"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTemplate(string name, string message, Guid? id)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        try
        {
            await _whatsApp.SaveTemplateAsync(
                BuildingId, name, message,
                User.FindFirstValue(ClaimTypes.NameIdentifier), id,
                HttpContext.RequestAborted);
            TempData["Success"] = "تم حفظ قالب الرسالة.";
        }
        catch (ArgumentException ex) { TempData["Error"] = UserFacingArgumentMessage(ex); }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Handles the DeleteTemplate operation.</summary>
    [HttpPost, AdminPermission("integration.whatsapp.configure"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteTemplate(Guid id)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();
        var deleted = await _whatsApp.DeleteTemplateAsync(BuildingId, id, HttpContext.RequestAborted);
        TempData[deleted ? "Success" : "Error"] = deleted ? "تم حذف القالب." : "القالب غير موجود.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Handles the Generate operation.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Generate(
        string aptId, string templateId, string? amount, string? note,
        string? share, string? message)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();

        var extra = new Dictionary<string, string>
        {
            ["amount"] = amount ?? "",
            ["note"] = note ?? "",
            ["share"] = share ?? "",
            ["message"] = message ?? ""
        };

        try
        {
            var baseUrl = $"{Request.Scheme}://{Request.Host}{Request.PathBase}";
            var result = await _whatsApp.GenerateAsync(
                BuildingId, aptId, templateId, extra, baseUrl, HttpContext.RequestAborted);
            if (result is null) return NotFound();

            // Publish the same content to the resident's in-app inbox. WhatsApp remains
            // a user-confirmed wa.me draft; the browser cannot truthfully confirm delivery.
            var templateName = result.TemplateName;
            // Welcome messages contain bearer links (SetPin / QuickLogin). Never persist
            // those secrets in the in-app notification table.
            var notificationBody = string.Equals(templateId, "welcome", StringComparison.Ordinal)
                ? $"تم تجهيز رسالة الترحيب للشقة رقم {result.ApartmentNumber}. افتح WhatsApp لإرسالها مباشرة إلى رقم الساكن؛ الروابط المؤقتة لا تُحفظ داخل صندوق الإشعارات."
                : result.Message.Length <= 1000
                    ? result.Message
                    : result.Message[..997] + "...";
            await _notifications.CreateResidentNotificationAsync(
                BuildingId, aptId, templateName, notificationBody,
                "whatsapp-draft", "\U0001F4AC", HttpContext.RequestAborted);

            await _auditLogger.LogAsync(
                action: "notification.whatsapp_draft_created",
                buildingId: BuildingId,
                apartmentId: aptId,
                userId: User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
                userRole: "admin",
                metadata: new
                {
                    channel = "whatsapp",
                    deliveryStatus = "draft_ready",
                    inAppStatus = "published",
                    apartmentNumber = result.ApartmentNumber,
                    template = templateId
                },
                severity: "info");

            return View("Result", result);
        }
        catch (ArgumentException ex)
        {
            TempData["Error"] = UserFacingArgumentMessage(ex);
        }
        catch (InvalidOperationException ex)
        {
            TempData["Error"] = ex.Message;
        }
        return RedirectToAction(nameof(Index));
    }
}
