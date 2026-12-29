using BuildingManagement.Mobile.Application;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileIssuedInvoiceQrEndpoint(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        endpoints.MapGet("/api/v1/mobile/invoices/issued/{invoiceNo}/qr", async (
            string invoiceNo, ClaimsPrincipal user, MobileRequestAuthorizer access,
            InvoiceService invoices, QrSecurityService security, QrGeneratorService generator,
            IAuditLogger audit, HttpResponse response, CancellationToken ct) =>
        {
            response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
            response.Headers["Pragma"] = "no-cache";
            response.Headers["Referrer-Policy"] = "no-referrer";
            if (string.IsNullOrWhiteSpace(invoiceNo) || invoiceNo.Length > 128) return Results.BadRequest();
            var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
            var isResident = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase);
            var isAdmin = string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase);
            var isSuperAdmin = string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase);
            if (!isResident && !isAdmin && !isSuperAdmin) return Results.Forbid();
            if (isSuperAdmin)
            {
                if (!await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
            }
            else if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();

            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "invoices", ct))
                return Results.Forbid();

            var invoice = await invoices.GetIssuedInvoiceSnapshotAsync(invoiceNo, ct);
            if (invoice is null) return Results.NotFound();
            if (!string.Equals(buildingId, invoice.Building?.Id, StringComparison.OrdinalIgnoreCase))
                return Results.NotFound();
            if (isResident && !string.Equals(user.FindFirstValue("apartment_id"), invoice.Apt?.Id, StringComparison.OrdinalIgnoreCase))
                return Results.Forbid();

            var baseUrl = config["MobileApi:WebBaseUrl"];
            if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri) ||
                (baseUri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && baseUri.Scheme == Uri.UriSchemeHttp)))
                return Results.Problem("A valid HTTPS MobileApi:WebBaseUrl is required.", statusCode: 503);

            var signature = security.SignInvoiceVerification(invoice.InvoiceNo);
            var url = $"{baseUri.ToString().TrimEnd('/')}/Invoice/Verify?invoiceNo={Uri.EscapeDataString(invoice.InvoiceNo)}&signature={Uri.EscapeDataString(signature)}";
            var qr = Convert.ToBase64String(generator.GeneratePng(url, 12));
            await audit.LogAsync("mobile_issued_invoice_qr_view", buildingId, invoice.Apt?.Id,
                user.FindFirstValue(ClaimTypes.NameIdentifier), role,
                new { invoiceNo = invoice.InvoiceNo }, "info");
            return Results.Ok(new MobileIssuedInvoiceQrResponse(url, qr));
        }).RequireAuthorization("MobileBearer");
    }
}
