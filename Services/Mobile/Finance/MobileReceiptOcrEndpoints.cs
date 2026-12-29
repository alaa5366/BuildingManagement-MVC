using BuildingManagement.Mobile.Application;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileReceiptOcrEndpoint(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/api/v1/mobile/wallet/parse-receipt", async (
            HttpRequest request,
            ClaimsPrincipal user,
            MobileRequestAuthorizer access,
            [FromServices] OcrService ocr,
            [FromServices] TransactionParser parser,
            HttpResponse response, CancellationToken ct) =>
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
                !await access.HasFeatureAsync(user, "wallet", ct))
                return Results.Forbid();

            if (request.ContentLength is > 15 * 1024 * 1024)
                return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
            if (!request.HasFormContentType)
                return Results.BadRequest(new { success = false, error = "multipart_required" });

            var form = await request.ReadFormAsync(ct);
            var image = form.Files.GetFile("image");
            if (image is null || image.Length is <= 0 or > 10 * 1024 * 1024)
                return Results.BadRequest(new { success = false, error = "invalid_image_size" });

            await using var stream = image.OpenReadStream();
            if (!ImageSniffer.IsAllowedImage(stream))
                return Results.BadRequest(new { success = false, error = "invalid_image_content" });
            stream.Position = 0;

            var extractedText = ocr.ExtractText(stream);
            var parsed = parser.Parse(extractedText);
            if (parsed is null || parsed.Amount <= 0)
                return Results.Ok(new MobileReceiptParseResponse(false, null, null, null, null, null,
                    "لم نتمكن من قراءة الإيصال. أدخل البيانات يدوياً.", extractedText));

            if (parsed.IsFailed)
                return Results.Ok(new MobileReceiptParseResponse(false, null, null, parsed.Status,
                    parsed.Reference, parsed.Date, "الإيصال يشير إلى عملية فاشلة أو مرفوضة. لن يتم اعتمادها.", extractedText));

            var noteParts = new List<string>();
            if (!string.IsNullOrWhiteSpace(parsed.Date)) noteParts.Add($"التاريخ: {parsed.Date}");
            if (!string.IsNullOrWhiteSpace(parsed.Reference)) noteParts.Add($"المرجع: {parsed.Reference}");
            if (!string.IsNullOrWhiteSpace(parsed.RecipientAccount)) noteParts.Add($"حساب المستلم: {parsed.RecipientAccount}");
            if (!string.IsNullOrWhiteSpace(parsed.From)) noteParts.Add($"من: {parsed.From}");

            return Results.Ok(new MobileReceiptParseResponse(true, parsed.Amount,
                string.Join(" | ", noteParts), parsed.Status, parsed.Reference, parsed.Date,
                parsed.Status is "UNKNOWN" or "PENDING"
                    ? "تم استخراج البيانات مبدئياً. راجعها يدوياً قبل الإرسال."
                    : "تم استخراج البيانات. راجع المبلغ والتفاصيل قبل الإرسال.",
                null));
        })
        .RequireAuthorization("MobileBearer")
        .DisableAntiforgery()
        .WithMetadata(new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(15 * 1024 * 1024),
            new Microsoft.AspNetCore.Mvc.RequestFormLimitsAttribute { MultipartBodyLengthLimit = 15 * 1024 * 1024 });
    }
}
