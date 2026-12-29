using BuildingManagement.Mobile.Application;
using System.Globalization;
using System.Security.Claims;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileInvoiceQrEndpoint(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        endpoints.MapGet("/api/v1/mobile/invoices/{month}/qr", async (
            string month, ClaimsPrincipal user, MobileRequestAuthorizer access,
            InvoiceService invoices, QrSecurityService security, QrGeneratorService generator,
            IAuditLogger audit, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
                return Results.Forbid();
            if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();

            var buildingId = user.FindFirstValue("building_id");
            var apartmentId = user.FindFirstValue("apartment_id");
            if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
                !await access.HasFeatureAsync(user, "invoices", ct))
                return Results.Forbid();
            if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                return Results.BadRequest();

            var baseUrl = config["MobileApi:WebBaseUrl"];
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && baseUri.Scheme == Uri.UriSchemeHttp)))
                return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);

            InvoiceData? invoice;
            try
            {
                invoice = await invoices.BuildInvoiceDataAsync(buildingId, apartmentId, month, ct);
            }
            catch (InvoiceFinancialPeriodMissingException)
            {
                return Results.NotFound(new { error = "financial_period_unavailable" });
            }
            if (invoice is null) return Results.NotFound();

            var signature = security.SignInvoiceVerification(invoice.InvoiceNo);
            var url = $"{baseUri.ToString().TrimEnd('/')}/Invoice/Verify?invoiceNo={Uri.EscapeDataString(invoice.InvoiceNo)}&signature={Uri.EscapeDataString(signature)}";
            var bytes = generator.GeneratePng(url, 12);
            await audit.LogAsync("mobile_invoice_qr_view", buildingId, apartmentId,
                user.FindFirstValue(ClaimTypes.NameIdentifier), "resident",
                new { invoiceNo = invoice.InvoiceNo, month }, "info");
            return Results.File(bytes, "image/png", $"invoice-{invoice.InvoiceNo}-qr.png");
        }).RequireAuthorization("MobileBearer");
    }
}
