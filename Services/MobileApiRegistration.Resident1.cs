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


/// <summary>Mobile API endpoints for the Resident area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Resident mobile endpoints (segment 5).</summary>
    private static void MapResidentEndpoints5(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/resident/home-summary", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TenantFeatureEntitlementService featureEntitlements,
    TargetWalletReadService wallet, TargetPollsService polls, TargetMaintenanceService maintenance,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
        return Results.BadRequest(new { error = "resident_context_required" });

    var building = await wallet.GetBuildingShellAsync(buildingId, apartmentId, ct);
    var apartment = building?.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (building is null || apartment is null) return Results.NotFound();

    var enabledFeatures = await featureEntitlements.GetEnabledFeaturesForPrincipalAsync(user, ct);
    bool HasFeature(string feature) => enabledFeatures is null || enabledFeatures.Contains(feature);
    var hasWallet = HasFeature("wallet");
    var hasPolls = HasFeature("polls");
    var hasNotifications = HasFeature("notifications");
    var hasMaintenance = HasFeature("maintenance");
    var currentMonth = hasWallet
        ? await wallet.GetCurrentPeriodKeyAsync(building.Id, cancellationToken: ct)
        : DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
    var allWallet = hasWallet
        ? await wallet.GetApartmentAsync(building.Id, apartment.Id, null, currentMonth, cancellationToken: ct)
        : new TargetWalletSnapshot(0m, Array.Empty<WalletTransactionVm>(), Array.Empty<Deposit>());
    var monthWallet = hasWallet
        ? await wallet.GetApartmentAsync(building.Id, apartment.Id, currentMonth, currentMonth, cancellationToken: ct)
        : new TargetWalletSnapshot(0m, Array.Empty<WalletTransactionVm>(), Array.Empty<Deposit>());
    var allTransactions = allWallet.Transactions.ToList();
    var monthTransactions = monthWallet.Transactions.ToList();
    var paidThisMonth = monthTransactions.Where(item => item.Type == "deposit" && item.Status == "confirmed").Sum(item => item.Amount);
    var totalPaid = allTransactions.Where(item => item.Type == "deposit" && item.Status == "confirmed").Sum(item => item.Amount);
    var totalExpenses = -allTransactions.Where(item => item.Type == "expense").Sum(item => item.Amount);
    var totalRevenue = allTransactions.Where(item => item.Type == "revenue").Sum(item => item.Amount);
    var expectedMonthly = apartment.MonthlyFee;
    var progress = expectedMonthly > 0 ? Math.Min(100, (int)Math.Round(paidThisMonth / expectedMonthly * 100m)) : 0;
    var lastDeposit = monthTransactions.Where(item => item.Type == "deposit" && item.Status == "confirmed")
        .OrderByDescending(item => item.CreatedAt).FirstOrDefault();
    var recent = allTransactions.Where(item => item.Type != "carry_over")
        .OrderByDescending(item => item.CreatedAt).Take(5)
        .Select(item => new MobileResidentActivityDto(item.Type, item.Status, item.Amount, item.Note, item.CreatedAt)).ToArray();
    var monthsCount = hasWallet ? await wallet.GetFinancialPeriodCountAsync(building.Id, ct) : 0;
    var unreadCount = hasNotifications
        ? await notifications.GetUnreadCountForResidentAsync(building.Id, apartment.Id, ct) : 0;
    var activePolls = hasPolls
        ? await polls.GetPageAsync(building.Id, 1, 3, activeOnly: true, ct) : null;
    var maintenanceItems = hasMaintenance
        ? await maintenance.GetResidentLogAsync(building.Id, ct) : [];
    var openMaintenance = maintenanceItems.Count(item =>
        item.Status.Equals("open", StringComparison.OrdinalIgnoreCase) ||
        item.Status.Equals("inprogress", StringComparison.OrdinalIgnoreCase));

    return Results.Ok(new MobileResidentHomeSummaryResponse(
        building.Name, apartment.Number.ToString(CultureInfo.InvariantCulture), currentMonth,
        allWallet.Balance, paidThisMonth, expectedMonthly, progress, totalPaid, totalExpenses,
        totalRevenue, monthsCount, unreadCount, activePolls?.Items.Count ?? 0, openMaintenance,
        lastDeposit?.Amount ?? 0m, lastDeposit?.CreatedAt ?? "", recent));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/qr/apartments", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetQrService targetQr,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "qr_access", ct))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var page = await targetQr.GetBuildingPageAsync(buildingId, ct);
    if (page is null) return Results.NotFound();
    return Results.Ok(page.Apartments.Select(item => new MobileQrApartmentOption(
        item.ApartmentId, item.ApartmentNumber, item.FloorLabel, item.Owner)).ToArray());
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/qr/apartment-badge", async (
    ClaimsPrincipal user, string? apartmentId, MobileRequestAuthorizer access,
    TargetQrService targetQr, QrGeneratorService generator, HttpContext http,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!await access.HasFeatureAsync(user, "qr_access", ct)) return Results.Forbid();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    var targetApartmentId = role == "resident" ? user.FindFirstValue("apartment_id") : apartmentId;
    if (role != "resident" &&
        (role != "admin" || user.HasClaim("impersonated", "true") ||
         !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct)))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(targetApartmentId))
        return Results.BadRequest(new { error = "apartment_context_required" });
    var apartment = await targetQr.GetApartmentAsync(buildingId, targetApartmentId, requireActive: true, ct);
    if (apartment is null) return Results.NotFound();
    var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";
    var loginUrl = generator.GetApartmentLoginUrl(baseUrl, apartment.BuildingId,
        apartment.FloorOrder, apartment.ApartmentNumber);
    var png = generator.GeneratePng(loginUrl, 10);
    http.Response.Headers.CacheControl = "no-store, no-cache, max-age=0";
    http.Response.Headers.Pragma = "no-cache";
    http.Response.Headers["Referrer-Policy"] = "no-referrer";
    return Results.File(png, "image/png", $"Apartment-{apartment.ApartmentNumber}-QR.png");
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/qr/access-link", async (
    MobileQrAccessLinkRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetQrService targetQr, QrAuthService qrAuth, QrTokenStoreService tokenStore,
    HttpContext http, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "qr_access", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.ApartmentId) || request.ApartmentId.Length > 64 ||
        request.Minutes is < 1 or > 60)
        return Results.ValidationProblem(new Dictionary<string, string[]>
        {
            ["request"] = ["اختر شقة صالحة ومدة من دقيقة إلى 60 دقيقة."]
        });
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var apartment = await targetQr.GetApartmentAsync(buildingId, request.ApartmentId, requireActive: true, ct);
    if (apartment is null) return Results.NotFound();
    var (token, payload, expiresAt) = qrAuth.GenerateAccessToken(
        buildingId, apartment.ApartmentId, request.Minutes, request.OneTime,
        user.Identity?.Name ?? user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "admin");
    if (!await tokenStore.SaveTokenAsync(payload))
        return Results.Json(new { error = "qr_token_persistence_failed" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    var baseUrl = $"{http.Request.Scheme}://{http.Request.Host}";
    http.Response.Headers.CacheControl = "no-store, no-cache, max-age=0";
    http.Response.Headers.Pragma = "no-cache";
    http.Response.Headers["Referrer-Policy"] = "no-referrer";
    return Results.Ok(new MobileQrAccessLinkResponse(apartment.ApartmentId,
        apartment.ApartmentNumber, apartment.BuildingName,
        $"{baseUrl}/QrAccess/Enter?token={Uri.EscapeDataString(token)}",
        DateTime.SpecifyKind(expiresAt, DateTimeKind.Utc), request.OneTime));
}).RequireAuthorization("MobileBearer");
    }
}
