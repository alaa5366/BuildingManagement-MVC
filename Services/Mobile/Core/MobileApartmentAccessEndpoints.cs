using BuildingManagement.Mobile.Application;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileApartmentAccessEndpoints(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        static bool IsAdmin(ClaimsPrincipal user) =>
            string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase);

        static async Task<bool> CanManageAsync(ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
            IsAdmin(user) && !user.HasClaim("impersonated", "true") &&
            await access.IsCurrentContextValidAsync(user, ct) &&
            await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) &&
            await access.HasFeatureAsync(user, "building_management", ct) &&
            await access.HasFeatureAsync(user, "resident_management", ct);

        string? GetBaseUrl()
        {
            var configured = config["MobileApi:WebBaseUrl"];
            if (!Uri.TryCreate(configured, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && uri.Scheme == Uri.UriSchemeHttp)))
                return null;
            return uri.ToString().TrimEnd('/');
        }

        endpoints.MapPost("/api/v1/mobile/building-management/apartments/{apartmentId}/quick-qr", async (
            string apartmentId, MobileQuickQrRequest request, ClaimsPrincipal user,
            MobileRequestAuthorizer access, TargetQrService targetQr, QrSecurityService security,
            QrGeneratorService generator, IAuditLogger audit, HttpResponse response, CancellationToken ct) =>
        {
            if (!await CanManageAsync(user, access, ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            if (request.ValidityMinutes is < 1 or > 60 || (!request.OneTime && request.MaxUses is < 1 or > 100))
                return Results.BadRequest(new { error = "invalid_qr_options" });
            var apt = await targetQr.GetApartmentAsync(buildingId, apartmentId, true, ct);
            if (apt is null) return Results.NotFound();
            var options = new QuickQrOptions
            {
                BuildingId = apt.BuildingId, AptId = apt.ApartmentId, AptNumber = apt.ApartmentNumber,
                FloorOrder = apt.FloorOrder, Validity = TimeSpan.FromMinutes(request.ValidityMinutes),
                OneTime = request.OneTime, MaxUses = request.OneTime ? 1 : request.MaxUses
            };
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var token = security.GenerateQuickToken(options);
            var baseUrl = GetBaseUrl();
            if (baseUrl is null) return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);
            var url = $"{baseUrl}/Account/QuickLogin?token={Uri.EscapeDataString(token)}";
            var png = Convert.ToBase64String(generator.GeneratePng(url, 12));
            await audit.LogAsync("apartment.quick_qr_created", buildingId, apt.ApartmentId,
                user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
                new { validityMinutes = request.ValidityMinutes, oneTime = request.OneTime, maxUses = options.MaxUses }, "info");
            return Results.Ok(new MobileApartmentQrResponse(url, png, request.ValidityMinutes, request.OneTime, options.MaxUses));
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/building-management/apartments/{apartmentId}/recovery-qr", async (
            string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ApartmentRecoveryService recovery, HttpResponse response, CancellationToken ct) =>
        {
            if (!await CanManageAsync(user, access, ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            var baseUrl = GetBaseUrl();
            if (baseUrl is null) return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var result = await recovery.IssueAsync(buildingId, apartmentId, baseUrl, actor, ct);
            if (result.Outcome == ApartmentRecoveryOutcome.NotFound) return Results.NotFound();
            if (result.Outcome != ApartmentRecoveryOutcome.Issued || result.View is null)
                return Results.Conflict(new { error = result.ErrorMessage ?? result.Outcome.ToString(), outcome = result.Outcome.ToString() });
            return Results.Ok(new MobileApartmentRecoveryQrResponse(result.View.BuildingName,
                result.View.ApartmentNumber, result.View.ApartmentPhone, result.View.QuickUrl,
                result.View.WhatsAppLink, result.View.QrBase64, result.View.ExpiresInMinutes));
        }).RequireAuthorization("MobileBearer");

        endpoints.MapDelete("/api/v1/mobile/building-management/apartments/{apartmentId}/recovery-qr", async (
            string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ApartmentRecoveryService recovery, CancellationToken ct) =>
        {
            if (!await CanManageAsync(user, access, ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            var result = await recovery.CancelAsync(buildingId, apartmentId, actor, ct);
            if (result.Outcome == ApartmentRecoveryOutcome.NotFound) return Results.NotFound();
            return Results.Ok(new { revoked = result.Outcome == ApartmentRecoveryOutcome.Revoked, outcome = result.Outcome.ToString() });
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/building-management/apartments/{apartmentId}/welcome", async (
            string apartmentId, MobileApartmentWelcomeRequest request, ClaimsPrincipal user,
            MobileRequestAuthorizer access, [FromServices] ApartmentWelcomeService welcome, IAuditLogger audit, HttpResponse response, CancellationToken ct) =>
        {
            if (!await CanManageAsync(user, access, ct)) return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            if (request.ValidityHours is < 1 or > 72) return Results.BadRequest(new { error = "invalid_validity_hours" });
            var baseUrl = GetBaseUrl();
            if (baseUrl is null) return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            var result = await welcome.GenerateAsync(buildingId, apartmentId, request.ValidityHours, baseUrl, ct);
            if (result.Outcome == ApartmentWelcomeOutcome.NotFound) return Results.NotFound();
            if (result.Outcome != ApartmentWelcomeOutcome.Generated || result.View is null)
                return Results.Conflict(new { error = result.ErrorMessage ?? result.Outcome.ToString(), outcome = result.Outcome.ToString() });
            await audit.LogAsync("apartment.welcome_draft_created", buildingId, apartmentId,
                user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
                new { validityHours = result.View.ValidityHours, apartmentNumber = result.View.ApartmentNumber }, "info");
            return Results.Ok(new MobileApartmentWelcomeResponse(result.View.BuildingName,
                result.View.BuildingNumber, result.View.ApartmentNumber, result.View.ApartmentPhone,
                result.View.FloorLabel, result.View.QuickUrl, result.View.MessageText,
                result.View.WhatsAppLink, result.View.QrBase64, result.View.ValidityHours));
        }).RequireAuthorization("MobileBearer");
    }
}
