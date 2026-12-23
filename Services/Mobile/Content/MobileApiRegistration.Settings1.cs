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


/// <summary>Mobile API endpoints for the Settings area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Settings mobile endpoints (segment 6).</summary>
    private static void MapSettingsEndpoints6(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/settings/own", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, SettingsService settings,
    TwoFactorService twoFactor, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var profile = await settings.GetOwnAsync(accountId, role,
        user.FindFirstValue("building_id"), user.FindFirstValue("apartment_id"));
    var canManageMfa = !user.HasClaim("impersonated", "true") &&
        (role is "admin" or "building-admin" or "superadmin") &&
        await twoFactor.CanManageMfaSettingsAsync(accountId, ct);
    var canDisableMfa = !user.HasClaim("impersonated", "true") &&
        (role is "admin" or "building-admin") &&
        await twoFactor.CanDisableOptionalMfaAsync(accountId, ct);
    return Results.Ok(new MobileOwnSettingsResponse(
        profile.DisplayName, profile.LegalName, profile.PrimaryEmail, profile.PrimaryPhone,
        profile.Whatsapp, profile.PhotoUrl, profile.Language, profile.PreferredPaymentMethod,
        new MobileNotificationPreferencesDto(
            profile.NotificationPreferences.WhatsApp,
            profile.NotificationPreferences.Email,
            profile.NotificationPreferences.InApp),
        profile.TwoFactorEnabled, canManageMfa, canDisableMfa,
        profile.LoginEmail, profile.ExternalProvider, profile.AccountStatus,
        profile.TwoFactorEnrolledAtUtc, profile.TwoFactorLastVerifiedAtUtc,
        profile.MustChangePin, profile.UnusedRecoveryCodes,
        profile.ApartmentLabel, profile.ApartmentNumber, profile.UpdatedAt, profile.UpdatedBy,
        profile.CreatedAtUtc, profile.LastLoginAtUtc));
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/settings/own", async (
    MobileOwnSettingsUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    SettingsService settings, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(request.DisplayName) || request.DisplayName.Trim().Length is < 2 or > 160)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["displayName"] = ["اسم العرض مطلوب (من 2 إلى 160 حرفاً)."] });
    // The current PIN may be a legacy short value; only the new PIN must be 6-12 digits.
    if (!string.IsNullOrWhiteSpace(request.NewPin) &&
        (request.NewPin != request.ConfirmNewPin || string.IsNullOrWhiteSpace(request.CurrentPin) ||
         request.NewPin.Length is < 6 or > 12 || request.NewPin.Any(ch => ch < '0' || ch > '9') ||
         request.CurrentPin.Length is < 4 or > 12 || request.CurrentPin.Any(ch => ch < '0' || ch > '9')))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["pin"] = ["تغيير PIN يتطلب الرقم الحالي ورقماً جديداً من 6 إلى 12 رقماً متطابقاً."] });

    var currentProfile = await settings.GetOwnAsync(accountId, role, buildingId, apartmentId);
    var requestedEmail = string.IsNullOrWhiteSpace(request.PrimaryEmail) ? null : request.PrimaryEmail.Trim();
    var currentEmail = string.IsNullOrWhiteSpace(currentProfile.PrimaryEmail) ? null : currentProfile.PrimaryEmail.Trim();
    var requestedPhone = string.IsNullOrWhiteSpace(request.PrimaryPhone) ? null : request.PrimaryPhone.Trim();
    var currentPhone = string.IsNullOrWhiteSpace(currentProfile.PrimaryPhone) ? null : currentProfile.PrimaryPhone.Trim();
    var requestedWhatsapp = string.IsNullOrWhiteSpace(request.Whatsapp) ? null : request.Whatsapp.Trim();
    var currentWhatsapp = string.IsNullOrWhiteSpace(currentProfile.Whatsapp) ? null : currentProfile.Whatsapp.Trim();
    var contactChanged =
        !string.Equals(requestedEmail, currentEmail, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(requestedPhone, currentPhone, StringComparison.Ordinal) ||
        !string.Equals(requestedWhatsapp, currentWhatsapp, StringComparison.Ordinal);
    if ((role is "resident" or "admin") && contactChanged && string.IsNullOrWhiteSpace(request.CurrentPin))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["currentPin"] = ["أدخل PIN الحالي لتغيير بيانات الاتصال."] });

    var model = new OwnSettings
    {
        DisplayName = request.DisplayName.Trim(), LegalName = request.LegalName,
        PrimaryEmail = request.PrimaryEmail, PrimaryPhone = request.PrimaryPhone,
        Whatsapp = request.Whatsapp, PhotoUrl = request.PhotoUrl,
        ApartmentLabel = request.ApartmentLabel,
        Language = request.Language, PreferredPaymentMethod = request.PreferredPaymentMethod,
        NotificationPreferences = new NotificationPreferences
        {
            WhatsApp = request.NotificationPreferences.WhatsApp,
            Email = request.NotificationPreferences.Email,
            InApp = request.NotificationPreferences.InApp
        }
    };
    try
    {
        await settings.SaveOwnAsync(accountId, model, accountId, role, buildingId, apartmentId);
        await settings.UpdateOwnIdentityProfileAsync(accountId, role, buildingId, apartmentId,
            model, string.IsNullOrWhiteSpace(request.NewPin) ? null : request.NewPin, request.CurrentPin);
        return Results.NoContent();
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");


endpoints.MapGet("/api/v1/mobile/settings/building", async (
    string? buildingId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    SettingsService settings, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var scopedBuildingId = user.FindFirstValue("building_id");
    if (role.Equals("superadmin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsBuilding, ct))
            return Results.Forbid();
        if (string.IsNullOrWhiteSpace(buildingId)) return Results.BadRequest(new { error = "building_id_required" });
    }
    else
    {
        if (!role.Equals("admin", StringComparison.OrdinalIgnoreCase) ||
            !await access.CanAccessAsync(user, AdminPermissions.ManageSettingsBuilding, ct))
            return Results.Forbid();
        if (string.IsNullOrWhiteSpace(scopedBuildingId) ||
            (!string.IsNullOrWhiteSpace(buildingId) && !string.Equals(buildingId, scopedBuildingId, StringComparison.OrdinalIgnoreCase)))
            return Results.Forbid();
        buildingId = scopedBuildingId;
    }
    var model = await settings.GetBuildingAsync(buildingId!);
    return Results.Ok(new MobileBuildingSettingsResponse(model.DisplayName, model.Address,
        model.WhatsappNumber, model.InvoiceDayOfMonth, model.ExpenseDistribution,
        model.VotingQuorumPercent, model.Currency, model.UpdatedAt, model.UpdatedBy));
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/settings/building", async (
    MobileBuildingSettingsUpdateRequest request, string? buildingId, ClaimsPrincipal user,
    MobileRequestAuthorizer access, SettingsService settings, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var scopedBuildingId = user.FindFirstValue("building_id");
    if (role.Equals("superadmin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsBuilding, ct))
            return Results.Forbid();
        if (string.IsNullOrWhiteSpace(buildingId)) return Results.BadRequest(new { error = "building_id_required" });
    }
    else
    {
        if (!role.Equals("admin", StringComparison.OrdinalIgnoreCase) ||
            !await access.CanAccessAsync(user, AdminPermissions.ManageSettingsBuilding, ct))
            return Results.Forbid();
        if (string.IsNullOrWhiteSpace(scopedBuildingId) ||
            (!string.IsNullOrWhiteSpace(buildingId) && !string.Equals(buildingId, scopedBuildingId, StringComparison.OrdinalIgnoreCase)))
            return Results.Forbid();
        buildingId = scopedBuildingId;
    }
    if (request.InvoiceDayOfMonth is < 1 or > 28 ||
        request.VotingQuorumPercent is < 1 or > 100 ||
        request.ExpenseDistribution is not ("equal" or "by_area" or "by_residents" or "by_opened") ||
        request.Currency is not ("EGP" or "SAR" or "AED" or "USD"))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["settings"] = ["إعدادات المبنى غير صالحة."] });
    await settings.SaveBuildingAsync(buildingId!, new BuildingSettings
    {
        DisplayName = request.DisplayName, Address = request.Address, WhatsappNumber = request.WhatsappNumber,
        InvoiceDayOfMonth = request.InvoiceDayOfMonth, ExpenseDistribution = request.ExpenseDistribution,
        VotingQuorumPercent = request.VotingQuorumPercent, Currency = request.Currency
    }, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", role);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/settings/global", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, SettingsService settings, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct))
        return Results.Forbid();
    var model = await settings.GetGlobalAsync();
    return Results.Ok(new MobileGlobalSettingsResponse(
        model.AppName, model.DefaultLanguage, model.FeatureFlags.EnablePolls,
        model.FeatureFlags.EnableMaintenance, model.FeatureFlags.EnableOcr,
        model.FeatureFlags.EnableQrAccess, model.FeatureFlags.EnableWhatsApp,
        model.Security.SessionTimeoutDays, model.Security.MaxPinAttempts,
        !string.IsNullOrWhiteSpace(model.WhatsappApiToken) && !string.IsNullOrWhiteSpace(model.WhatsappPhoneId),
        !string.IsNullOrWhiteSpace(model.CloudinaryCloudName) && !string.IsNullOrWhiteSpace(model.CloudinaryApiKey),
        model.UpdatedAt, model.UpdatedBy));
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/settings/global", async (
    MobileGlobalSettingsUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    SettingsService settings, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.AppName) || request.AppName.Trim().Length > 120 ||
        request.SessionTimeoutDays is < 1 or > 365 || request.MaxPinAttempts is < 1 or > 100 ||
        request.DefaultLanguage is not ("ar" or "en" or "fr" or "de"))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["settings"] = ["إعدادات المنصة غير صالحة."] });
    await settings.SaveGlobalMobileAsync(new GlobalSettings
    {
        AppName = request.AppName.Trim(), DefaultLanguage = request.DefaultLanguage,
        FeatureFlags = new FeatureFlags
        {
            EnablePolls = request.EnablePolls, EnableMaintenance = request.EnableMaintenance,
            EnableOcr = request.EnableOcr, EnableQrAccess = request.EnableQrAccess,
            EnableWhatsApp = request.EnableWhatsApp
        },
        Security = new SecuritySettings
        {
            SessionTimeoutDays = request.SessionTimeoutDays, MaxPinAttempts = request.MaxPinAttempts
        }
    }, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "",
        request.WhatsappApiToken, request.WhatsappPhoneId,
        request.CloudinaryCloudName, request.CloudinaryApiKey);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer");


endpoints.MapGet("/api/v1/mobile/settings/buildings", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsBuilding, ct))
        return Results.Forbid();
    var items = await buildings.GetSummariesAsync();
    return Results.Ok(items.Select(item =>
        new MobileBuildingOptionDto(item.Id, item.Name, item.BuildingNumber ?? "")));
}).RequireAuthorization("MobileBearer");


endpoints.MapPost("/api/v1/mobile/settings/mfa/setup", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TwoFactorService twoFactor,
    IMemoryCache cache, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    if (user.HasClaim("impersonated", "true") ||
        role is not ("admin" or "building-admin") ||
        !await twoFactor.CanManageMfaSettingsAsync(accountId, ct))
        return Results.Forbid();
    if (await twoFactor.IsEnabledAsync(accountId, ct))
        return Results.Conflict(new { error = "mfa_already_enabled" });
    var secret = TwoFactorService.CreateSecret();
    var setupToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(36));
    var key = "mobile-mfa-setup:" + accountId + ":" + setupToken;
    cache.Set(key, secret, TimeSpan.FromMinutes(10));
    var accountName = user.FindFirstValue(ClaimTypes.Email) ?? user.Identity?.Name ?? "administrator";
    var uri = TwoFactorService.CreateProvisioningUri(secret, accountName);
    return Results.Ok(new MobileMfaSetupResponse(setupToken, secret, uri, DateTimeOffset.UtcNow.AddMinutes(10)));
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/settings/mfa/enable", async (
    MobileMfaEnableRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TwoFactorService twoFactor, IMemoryCache cache, MobileSessionStore sessions, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    if (user.HasClaim("impersonated", "true") ||
        role is not ("admin" or "building-admin") ||
        !await twoFactor.CanManageMfaSettingsAsync(accountId, ct))
        return Results.Forbid();
    var key = "mobile-mfa-setup:" + accountId + ":" + request.SetupToken;
    if (string.IsNullOrWhiteSpace(request.SetupToken) || request.SetupToken.Length > 256 ||
        string.IsNullOrWhiteSpace(request.Code) || !cache.TryGetValue<string>(key, out var secret) ||
        string.IsNullOrWhiteSpace(secret))
        return Results.BadRequest(new { error = "mfa_setup_expired" });
    var codes = await twoFactor.EnableAsync(accountId, secret, request.Code.Trim(), ct);
    cache.Remove(key);
    if (codes is null) return Results.BadRequest(new { error = "mfa_code_invalid" });
    await sessions.RevokeAccountAsync(accountId, ct);
    return Results.Ok(new MobileMfaRecoveryCodesResponse(codes));
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/settings/mfa/disable", async (
    MobileMfaDisableRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TwoFactorService twoFactor, MobileSessionStore sessions, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    if (user.HasClaim("impersonated", "true") ||
        role is not ("admin" or "building-admin") ||
        !await twoFactor.CanDisableOptionalMfaAsync(accountId, ct))
        return Results.Forbid();
    if (!await twoFactor.DisableAsync(accountId, request.Code?.Trim() ?? "", ct))
        return Results.BadRequest(new { error = "mfa_code_invalid_or_not_optional" });
    await sessions.RevokeAccountAsync(accountId, ct);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");


endpoints.MapPost("/api/v1/mobile/settings/mfa/verify", async (
    MobileMfaSettingsVerifyRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TwoFactorService twoFactor, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var accountId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    if (user.HasClaim("impersonated", "true") ||
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        !await twoFactor.IsEnabledAsync(accountId, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Code) ||
        !await twoFactor.VerifyAndConsumeAsync(accountId, request.Code.Trim(), ct))
        return Results.BadRequest(new { error = "mfa_code_invalid" });
    return Results.NoContent();
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");
    }
}
