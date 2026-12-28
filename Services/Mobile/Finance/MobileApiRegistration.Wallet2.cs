using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;


/// <summary>Mobile API endpoints for the Wallet area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Wallet mobile endpoints (segment 20).</summary>
    private static void MapWalletEndpoints20(IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {

endpoints.MapPost("/api/v1/mobile/invoices/issue", async (
    MobileInvoiceIssueRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] InvoiceService invoices, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "invoices", ct))
        return Results.Forbid();
    var month = string.IsNullOrWhiteSpace(request.Month)
        ? await invoices.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct)
        : request.Month;
    if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["الفترة المالية يجب أن تكون بصيغة yyyy-MM."] });
    try
    {
        var invoice = await invoices.BuildInvoiceDataAsync(buildingId, apartmentId, month, ct);
        if (invoice is null) return Results.NotFound();
        return Results.Ok(new MobileInvoiceResponse(
            invoice.InvoiceNo, invoice.IssueDate, invoice.Building.Name, invoice.Building.BuildingNumber,
            invoice.Apt.Number.ToString(CultureInfo.InvariantCulture), invoice.MonthKey, invoice.CurrencyCode, invoice.PreviousBalance,
            invoice.MonthDeposits, invoice.MonthFee, invoice.MonthExpensesShare,
            invoice.MonthRevenuesShare, invoice.Balance, invoice.QrPayload));
    }
    catch (InvoiceFinancialPeriodMissingException)
    {
        return Results.NotFound(new { error = "الفترة المالية غير متاحة." });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/invoices/{month}/pdf", async (
    string month, ClaimsPrincipal user, HttpRequest request, HttpResponse response, MobileRequestAuthorizer access,
    [FromServices] InvoiceService invoices, [FromServices] InvoicePdfService pdf,
    [FromServices] QrSecurityService qrSecurity, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "invoices", ct))
        return Results.Forbid();
    if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.BadRequest();
    try
    {
        var invoice = await invoices.BuildInvoiceDataAsync(buildingId, apartmentId, month, ct);
        if (invoice is null) return Results.NotFound();
        var webBaseUrl = config["MobileApi:WebBaseUrl"];
        if (string.IsNullOrWhiteSpace(webBaseUrl) ||
            !Uri.TryCreate(webBaseUrl, UriKind.Absolute, out var webBaseUri) ||
            (webBaseUri.Scheme != Uri.UriSchemeHttps &&
             !(environment.IsDevelopment() && webBaseUri.Scheme == Uri.UriSchemeHttp)))
            return Results.Problem("A valid HTTPS public web base URL is required outside Development.", statusCode: 503);
        var signature = qrSecurity.SignInvoiceVerification(invoice.InvoiceNo);
        invoice.QrPayload = $"{webBaseUri.ToString().TrimEnd('/')}/Invoice/Verify?invoiceNo={Uri.EscapeDataString(invoice.InvoiceNo)}&signature={Uri.EscapeDataString(signature)}";
        var requestedCulture = request.Headers.AcceptLanguage.ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(value => value.Split(';')[0].Trim())
            .FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        CultureInfo? requestedCultureInfo = null;
        if (!string.IsNullOrWhiteSpace(requestedCulture))
        {
            try { requestedCultureInfo = CultureInfo.GetCultureInfo(requestedCulture); }
            catch (CultureNotFoundException) { /* ignore unsupported Accept-Language and use the default culture */ }
        }
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUiCulture = CultureInfo.CurrentUICulture;
        try
        {
            if (requestedCultureInfo is not null)
            {
                CultureInfo.CurrentCulture = requestedCultureInfo;
                CultureInfo.CurrentUICulture = requestedCultureInfo;
            }
            var bytes = pdf.Generate(invoice);
            response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
            response.Headers.Pragma = "no-cache";
            response.Headers["X-Content-Type-Options"] = "nosniff";
            await audit.LogAsync("mobile_invoice_pdf_download", buildingId, apartmentId,
                user.FindFirstValue(ClaimTypes.NameIdentifier), "resident",
                new { invoiceNo = invoice.InvoiceNo, month, culture = CultureInfo.CurrentUICulture.Name });
            return Results.File(bytes, "application/pdf", $"invoice-{invoice.InvoiceNo}.pdf");
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUiCulture;
        }
    }
    catch (InvoiceFinancialPeriodMissingException)
    {
        return Results.NotFound();
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/deposits", async (
    MobileDepositCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] TargetWalletReadService wallet, [FromServices] TargetDepositWorkflowService deposits,
    [FromServices] TargetAccountIdentityResolver identities, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();
    if (request.Amount <= 0 || request.Amount > 999999999999999m ||
        decimal.Round(request.Amount, 4, MidpointRounding.AwayFromZero) != request.Amount ||
        (request.Note?.Length ?? 0) > 1000 ||
        !Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["deposit"] = ["بيانات الإيداع غير صحيحة."] });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var month = string.IsNullOrWhiteSpace(request.Month)
        ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct)
        : request.Month;
    if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["الفترة المالية غير صحيحة."] });
    var submission = await wallet.GetSubmissionContextAsync(buildingId, month, ct);
    if (submission is null) return Results.Conflict(new { error = "الفترة المالية مغلقة أو غير متاحة." });
    try
    {
        var id = await deposits.CreatePendingAsync(buildingId, apartmentId, submission.PeriodId,
            actorId.Value, request.Amount, submission.CurrencyCode, commandId.ToString("N"),
            ct, request.Note);
        return Results.Ok(new MobileDepositCreatedResponse(id.ToString("D"), "pending",
            request.Amount, submission.CurrencyCode, month));
    }
    catch (ArgumentException ex)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["deposit"] = [ex.Message] });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/deposits/history", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.read", ct))
        return Results.Forbid();
    var months = await wallet.GetFinancialPeriodKeysAsync(buildingId, ct);
    var month = months.LastOrDefault() ?? DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    var snapshot = await wallet.GetAdminSnapshotAsync(buildingId, month, ct);
    var items = snapshot.DepositHistory.Select(item => new MobileDepositHistoryDto(
        item.Deposit.Id, item.Deposit.Number, item.Deposit.Amount, item.Deposit.Note, item.Deposit.Status,
        item.MonthKey, DateTimeOffset.TryParse(item.Deposit.CreatedAt, out var submitted) ? submitted : DateTimeOffset.MinValue,
        item.Deposit.ConfirmedAt, item.Deposit.CancelledAt, item.Deposit.Receipt is not null)).ToArray();
    return Results.Ok(new MobileDepositHistoryResponse(items, items.Length));
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/deposits/pending", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] TargetWalletReadService wallet,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.read", ct))
        return Results.Forbid();
    var items = await wallet.GetPendingForBuildingAsync(buildingId, ct);
    return Results.Ok(new MobilePendingDepositsResponse(items.Select(item =>
        new MobilePendingDepositDto(item.PaymentDepositId.ToString("D"), item.ApartmentId,
            item.ApartmentNumber, item.ApartmentLabel, item.Amount, item.CurrencyCode,
            item.Note, item.SubmittedAtUtc, item.PeriodKey, item.Receipt is not null)).ToArray(), items.Count));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/receipt", async (
    Guid id, HttpRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] TargetDepositWorkflowService deposits, [FromServices] TargetAccountIdentityResolver identities,
    [FromServices] CloudinaryService cloudinary, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();
    if (request.ContentLength is > 15 * 1024 * 1024)
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    if (!request.HasFormContentType) return Results.BadRequest();
    var form = await request.ReadFormAsync(ct);
    var file = form.Files.GetFile("receipt");
    if (file is null || file.Length <= 0 || file.Length > 12 * 1024 * 1024)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["receipt"] = ["A receipt image up to 12 MB is required."] });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    if (!await deposits.CanAttachReceiptAsync(id, buildingId, apartmentId, actorId.Value, ct))
        return Results.NotFound();
    await using var stream = file.OpenReadStream();
    if (!ImageSniffer.IsAllowedImage(stream)) return Results.BadRequest(new { error = "Unsupported or invalid image content." });
    var receipt = await cloudinary.UploadReceiptAsync(stream, Path.GetFileName(file.FileName),
        buildingId, apartmentId, ct);
    if (receipt is null || !receipt.Success || string.IsNullOrWhiteSpace(receipt.Path) ||
        !string.Equals(receipt.DeliveryType, "authenticated", StringComparison.Ordinal))
        return Results.Problem("The receipt could not be securely stored.", statusCode: 503);
    var metadata = JsonSerializer.Serialize(receipt);
    try
    {
        var attached = await deposits.AttachReceiptAsync(id, buildingId, apartmentId, actorId.Value, metadata, ct);
        return attached ? Results.Ok(new { depositId = id, receiptAttached = true }) : Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer").WithMetadata(
    new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(15 * 1024 * 1024),
    new Microsoft.AspNetCore.Mvc.RequestFormLimitsAttribute { MultipartBodyLengthLimit = 15 * 1024 * 1024 });

endpoints.MapGet("/api/v1/mobile/deposits/{id:guid}/receipt", async (
    Guid id, ClaimsPrincipal user, HttpResponse response, MobileRequestAuthorizer access,
    [FromServices] WalletReceiptAccessService receipts, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();
    CloudinaryReceiptContent? content;
    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
        content = await receipts.GetForResidentAsync(buildingId, apartmentId, id, ct);
    }
    else if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessAsync(user, "deposit.read", ct)) return Results.Forbid();
        content = await receipts.GetForAdminAsync(buildingId, id, ct);
    }
    else return Results.Forbid();
    if (content is null) return Results.NotFound();
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    response.Headers["X-Content-Type-Options"] = "nosniff";
    return Results.File(content.Bytes, content.ContentType, enableRangeProcessing: false);
}).RequireAuthorization("MobileBearer");
    }
}
