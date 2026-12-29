using BuildingManagement.Mobile.Application;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileWhatsAppManagementEndpoints(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        static async Task<bool> CanUseAsync(ClaimsPrincipal user, MobileRequestAuthorizer access, string permission, CancellationToken ct) =>
            string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
            !user.HasClaim("impersonated", "true") &&
            await access.IsCurrentContextValidAsync(user, ct) &&
            await access.CanAccessAsync(user, "integration.whatsapp.send", ct) &&
            (permission == "integration.whatsapp.send" || await access.CanAccessAsync(user, "integration.whatsapp.configure", ct)) &&
            await access.HasFeatureAsync(user, "whatsapp", ct);

        endpoints.MapPost("/api/v1/mobile/whatsapp/templates", async (
            MobileWhatsAppSaveTemplateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] TargetWhatsAppService whatsApp, CancellationToken ct) =>
        {
            if (!await CanUseAsync(user, access, "integration.whatsapp.configure", ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            try
            {
                var id = await whatsApp.SaveTemplateAsync(buildingId, request.Name, request.Message,
                    actor, request.Id, ct);
                return Results.Ok(new { success = true, id });
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
        }).RequireAuthorization("MobileBearer");

        endpoints.MapDelete("/api/v1/mobile/whatsapp/templates/{id:guid}", async (
            Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] TargetWhatsAppService whatsApp, CancellationToken ct) =>
        {
            if (!await CanUseAsync(user, access, "integration.whatsapp.configure", ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            var deleted = await whatsApp.DeleteTemplateAsync(buildingId, id, ct);
            return deleted ? Results.Ok(new { success = true, id }) : Results.NotFound();
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/whatsapp/generate", async (
            MobileWhatsAppGenerateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] TargetWhatsAppService whatsApp, [FromServices] ApartmentWelcomeService welcome, TargetNotificationsService notifications,
            IAuditLogger audit, CancellationToken ct) =>
        {
            if (!await CanUseAsync(user, access, "integration.whatsapp.send", ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.ApartmentId) || request.ApartmentId.Length > 128 ||
                string.IsNullOrWhiteSpace(request.TemplateId) || request.TemplateId.Length > 128 ||
                (request.Amount?.Length ?? 0) > 100 || (request.Note?.Length ?? 0) > 1000 ||
                (request.Share?.Length ?? 0) > 100 || (request.Message?.Length ?? 0) > 2000)
                return Results.BadRequest(new { error = "invalid_whatsapp_request" });
            var baseUrl = config["MobileApi:WebBaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl) ||
                !Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && uri.Scheme == Uri.UriSchemeHttp)))
                return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);
            var extra = new Dictionary<string, string>
            {
                ["amount"] = request.Amount ?? "", ["note"] = request.Note ?? "",
                ["share"] = request.Share ?? "", ["message"] = request.Message ?? ""
            };
            try
            {
                string templateName;
                string message;
                string link;
                int apartmentNumber;
                string notificationBody;
                if (request.TemplateId == "welcome")
                {
                    var welcomeResult = await welcome.GenerateAsync(buildingId, request.ApartmentId, 24,
                        uri.ToString().TrimEnd('/'), ct);
                    if (welcomeResult.Outcome != ApartmentWelcomeOutcome.Generated || welcomeResult.View is null)
                        return Results.Conflict(new { error = welcomeResult.ErrorMessage ?? welcomeResult.Outcome.ToString() });
                    templateName = "رسالة ترحيب";
                    message = welcomeResult.View.MessageText;
                    link = welcomeResult.View.WhatsAppLink;
                    apartmentNumber = welcomeResult.View.ApartmentNumber;
                    notificationBody = $"تم تجهيز رسالة الترحيب للشقة رقم {apartmentNumber}. افتح WhatsApp لإرسالها؛ الروابط المؤقتة لا تُحفظ داخل صندوق الإشعارات.";
                }
                else
                {
                    var result = await whatsApp.GenerateAsync(buildingId, request.ApartmentId,
                        request.TemplateId, extra, uri.ToString().TrimEnd('/'), ct);
                    if (result is null) return Results.NotFound();
                    templateName = result.TemplateName;
                    message = result.Message;
                    link = result.Link;
                    apartmentNumber = result.ApartmentNumber;
                    notificationBody = message.Length <= 1000 ? message : message[..997] + "...";
                }
                await notifications.CreateResidentNotificationAsync(buildingId, request.ApartmentId,
                    templateName, notificationBody, "whatsapp-draft", "\U0001F4AC", ct);
                await audit.LogAsync("notification.whatsapp_draft_created", buildingId, request.ApartmentId,
                    actor, "admin", new { channel = "whatsapp", deliveryStatus = "draft_ready",
                        inAppStatus = "published", apartmentNumber, template = request.TemplateId }, "info");
                return Results.Ok(new MobileWhatsAppGenerateResponse(templateName,
                    apartmentNumber, message, link, "draft_ready"));
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
        }).RequireAuthorization("MobileBearer");
    }
}
