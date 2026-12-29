using BuildingManagement.Mobile.Application;
using System.Globalization;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileInvoiceWhatsAppEndpoint(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        endpoints.MapPost("/api/v1/mobile/invoices/whatsapp", async (
            MobileInvoiceWhatsAppRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            InvoiceService invoices, IAuditLogger audit, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            if (string.IsNullOrWhiteSpace(request.ApartmentId) || request.ApartmentId.Length > 128)
                return Results.BadRequest(new { error = "invalid_apartment" });

            var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
            var isAdmin = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase);
            var isSuperAdmin = string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase);
            if (!isAdmin && !isSuperAdmin) return Results.Forbid();
            if (user.HasClaim("impersonated", "true")) return Results.Forbid();
            if (isAdmin && !await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();

            var baseUrl = config["MobileApi:WebBaseUrl"];
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && baseUri.Scheme == Uri.UriSchemeHttp)))
                return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);

            var buildingId = user.FindFirstValue("building_id");
            if (isAdmin)
            {
                if (string.IsNullOrWhiteSpace(buildingId) ||
                    !await access.CanAccessAsync(user, "integration.whatsapp.send", ct) ||
                    !await access.HasFeatureAsync(user, "whatsapp", ct) ||
                    !await access.HasFeatureAsync(user, "invoices", ct))
                    return Results.Forbid();
            }
            else
            {
                if (!await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
                buildingId = await invoices.FindBuildingIdByApartmentAsync(request.ApartmentId, ct);
                if (string.IsNullOrWhiteSpace(buildingId)) return Results.NotFound();
            }

            var month = string.IsNullOrWhiteSpace(request.Month)
                ? await invoices.GetCurrentPeriodKeyAsync(buildingId, ct)
                : request.Month;
            if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return Results.BadRequest(new { error = "invalid_month" });

            InvoiceData? invoice;
            try
            {
                invoice = await invoices.BuildInvoiceDataAsync(buildingId, request.ApartmentId, month, ct);
            }
            catch (InvoiceFinancialPeriodMissingException)
            {
                return Results.Conflict(new { error = "financial_period_unavailable" });
            }
            if (invoice is null) return Results.NotFound();

            var phone = AuthHelpers.NormalizePhone(invoice.Apt.Phone);
            if (string.IsNullOrWhiteSpace(phone))
                return Results.Conflict(new { error = "apartment_phone_missing" });

            var loginUrl = WhatsAppTemplateService.BuildLoginUrl(baseUri.ToString().TrimEnd('/'));
            var message = $"مرحباً {invoice.Apt.Owner},\n" +
                $"فاتورة العمارة {invoice.Building.Name} — الشقة رقم {invoice.Apt.Number}\n" +
                $"الشهر: {invoice.MonthLabelText}\n" +
                $"رقم الفاتورة: {invoice.InvoiceNo}\n\n" +
                $"للاطلاع على الفاتورة PDF، سجّل الدخول بحساب الساكن من الرابط التالي:\n{loginUrl}\n\n" +
                "هذه رسالة إشعار فقط؛ لا تشارك بيانات الدخول مع أي شخص.";
            var link = WhatsAppTemplateService.BuildWaLink(phone, message);
            await audit.LogAsync("invoice_whatsapp_draft", buildingId, request.ApartmentId,
                user.FindFirstValue(ClaimTypes.NameIdentifier), role,
                new { aptNumber = invoice.Apt.Number, invoiceNo = invoice.InvoiceNo, monthKey = month,
                    phoneSuffix = phone.Length > 4 ? phone[^4..] : phone }, "info");
            return Results.Ok(new MobileInvoiceWhatsAppResponse(invoice.InvoiceNo,
                invoice.Apt.Number, message, link, "draft_ready"));
        }).RequireAuthorization("MobileBearer");
    }
}
