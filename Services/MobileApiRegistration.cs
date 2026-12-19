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

/// <summary>Registers and maps the native mobile API inside the primary MVC host.</summary>
public static class MobileApiRegistration
{
    /// <summary>Registers JWT bearer authentication, mobile services, and API policies without changing the MVC cookie default.</summary>
    public static void AddMobileApi(this IServiceCollection services, IConfiguration config, IWebHostEnvironment environment)
    {
var appDb = config.GetConnectionString("Default")
    ?? config.GetConnectionString("BuildingManagement");
// Mobile refresh sessions and MFA challenges live in the same application database.
var sessionsDb = appDb;
var signingKey = config["Jwt:SigningKey"];
var encryptionSecret = config["Encryption:SecretKey"];
if (string.IsNullOrWhiteSpace(appDb)) throw new InvalidOperationException("ConnectionStrings:BuildingManagement must be configured outside source control.");
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32) throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 UTF-8 bytes and must be stored as a secret.");
if (string.IsNullOrWhiteSpace(encryptionSecret)) throw new InvalidOperationException("Encryption:SecretKey must match the existing BuildingManagement encryption key and must be stored as a secret.");

var issuer = config["MobileApi:Issuer"] ?? "BuildingManagement.Mobile.Api";
var audience = config["MobileApi:Audience"] ?? "BuildingManagement.Mobile";
var accessMinutes = Math.Clamp(config.GetValue("MobileApi:AccessTokenMinutes", 10), 5, 30);
var refreshDays = Math.Clamp(config.GetValue("MobileApi:RefreshTokenDays", 30), 1, 90);
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));

services.AddScoped<MobileAuthenticationService>();
services.AddScoped<MobileRequestAuthorizer>();
services.AddScoped<TenantFeatureEntitlementService>();
services.AddScoped<TargetNotificationsService>();
services.AddScoped<TargetMaintenanceService>();
services.AddScoped<TargetWalletReadService>();
services.AddScoped<TargetDepositWorkflowService>();
services.AddScoped<TargetAccountIdentityResolver>();
services.AddScoped<AccountManagementService>();
services.AddScoped<TargetQrService>();
services.AddSingleton<QrAuthService>();
services.AddSingleton<QrGeneratorService>();
services.AddSingleton<QrTokenStoreService>();
services.AddScoped<InvoiceService>();
services.AddSingleton<InvoicePdfService>();
services.AddSingleton<QrSecurityService>();
services.AddSingleton<CloudinaryService>();
services.AddScoped<WalletReceiptAccessService>();
services.AddScoped<TargetPollsService>();
services.AddScoped<TargetFinanceReadService>();
services.AddScoped<TargetExpenseRevenueWorkflowService>();
services.AddScoped<CategoriesService>();
services.AddScoped<ReportsService>();
services.AddMemoryCache();

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.UseEnvironmentFonts = false;
var fontDirectory = Path.Combine(AppContext.BaseDirectory, "fonts");
if (Directory.Exists(fontDirectory))
{
    foreach (var fontFile in Directory.GetFiles(fontDirectory, "*.ttf"))
    {
        using var fontStream = File.OpenRead(fontFile);
        FontManager.RegisterFont(fontStream);
    }
}

services.AddSingleton<MobileMfaChallengeStore>();
services.AddSingleton<MobileSessionStore>();
services.AddSingleton(new MobileTokenIssuer(key, issuer, audience, accessMinutes));
services.AddAuthentication().AddJwtBearer("MobileBearer", options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = issuer,
        ValidateAudience = true, ValidAudience = audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = key,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = ClaimTypes.NameIdentifier, RoleClaimType = ClaimTypes.Role
    };
});
services.AddAuthorization(options => options.AddPolicy("MobileBearer", policy => policy.AddAuthenticationSchemes("MobileBearer").RequireAuthenticatedUser()));
services.AddProblemDetails();
    }

    /// <summary>Maps the versioned mobile API endpoints into the existing website.</summary>
    public static void MapMobileApi(this IEndpointRouteBuilder endpoints, IConfiguration config, IWebHostEnvironment environment)
    {
        var refreshDays = Math.Clamp(config.GetValue("MobileApi:RefreshTokenDays", 30), 1, 90);
endpoints.MapGet("/api/v1/mobile/health/ready", async (MobileSessionStore store, CancellationToken ct) => await store.IsReadyAsync(ct) ? Results.Ok(new { status = "ready" }) : Results.Json(new { status = "not_ready", reason = "mobile_session_schema_missing" }, statusCode: StatusCodes.Status503ServiceUnavailable));

endpoints.MapGet("/api/v1/mobile/info", () => Results.Ok(new
{
    name = "BuildingManagement Mobile API", version = "v1",
    supportedCultures = new[] { "ar", "en", "fr", "de" },
    roles = new[] { "resident", "admin", "superadmin" }
}));

endpoints.MapPost("/api/v1/mobile/auth/login", async (
    MobileLoginRequest request, MobileAuthenticationService auth, MobileTokenIssuer tokens,
    MobileSessionStore sessions, MobileMfaChallengeStore mfaChallenges, TwoFactorService twoFactor,
    IDbContextFactory<AppDbContext> dbFactory,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Identifier) || string.IsNullOrWhiteSpace(request.Credential) ||
        request.Credential.Length > 256 || request.Identifier.Length > 256 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["بيانات الدخول غير مكتملة أو غير صحيحة."] });

    var matches = await auth.AuthenticateAsync(request, ct);
    if (matches.Count == 0) return Results.Problem(title: "Invalid credentials", statusCode: StatusCodes.Status401Unauthorized);

    if (matches.Any(match => string.Equals(match.Role, "superadmin", StringComparison.OrdinalIgnoreCase)))
    {
        var superAdmin = matches.Count == 1
            ? matches.Single()
            : null;
        if (superAdmin is null || !superAdmin.UsesTargetIdentity ||
            string.IsNullOrWhiteSpace(superAdmin.Uid) || string.IsNullOrWhiteSpace(superAdmin.SecurityStamp) ||
            !await auth.IsContextStillAuthorizedAsync(superAdmin, ct))
            return Results.Unauthorized();

        var platformContext = new MobileContextDto("superadmin", superAdmin.Name ?? "", null, null, null,
            superAdmin.Permissions.ToArray());
        if (await twoFactor.IsEnabledAsync(superAdmin.Uid, ct))
        {
            var challengeToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            await mfaChallenges.CreateAsync(superAdmin, platformContext, request.DeviceId, challengeToken,
                DateTimeOffset.UtcNow.AddMinutes(5), ct);
            return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, platformContext,
                [platformContext], RequiresContextSelection: false, RequiresMfa: true, MfaChallengeToken: challengeToken));
        }

        var platformTokens = tokens.Create(superAdmin, platformContext);
        await sessions.CreateAsync(superAdmin, platformContext, request.DeviceId, platformTokens.RefreshToken,
            DateTimeOffset.UtcNow.AddDays(refreshDays), ct);
        return Results.Ok(new MobileLoginResponse(platformTokens.AccessToken, platformTokens.RefreshToken,
            platformTokens.ExpiresAtUtc, platformContext, [platformContext]));
    }

    var candidates = matches.SelectMany(match => ToContexts(match).Select(context => (Auth: match, Context: context)));
    if (!string.IsNullOrWhiteSpace(request.BuildingId))
        candidates = candidates.Where(x => string.Equals(x.Context.BuildingId, request.BuildingId, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(request.ApartmentId))
        candidates = candidates.Where(x => string.Equals(x.Context.ApartmentId, request.ApartmentId, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(request.AccountContextId))
        candidates = candidates.Where(x => string.Equals(x.Auth.Uid, request.AccountContextId, StringComparison.OrdinalIgnoreCase));
    var available = candidates.ToArray();
    if (available.Length == 0) return Results.Problem(title: "Context unavailable", statusCode: StatusCodes.Status403Forbidden);

    // Enrich only already-authorized contexts with friendly building/apartment labels.
    var selectedBuildingIds = available.Select(x => x.Context.BuildingId)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
    var selectedApartmentIds = available.Select(x => x.Context.ApartmentId)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
    await using (var contextDb = await dbFactory.CreateDbContextAsync(ct))
    {
        var buildingDetails = await contextDb.Buildings.AsNoTracking()
            .Where(x => selectedBuildingIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.BuildingNumber }).ToDictionaryAsync(x => x.Id, ct);
        var apartmentDetails = await contextDb.Apartments.AsNoTracking()
            .Where(x => selectedBuildingIds.Contains(x.BuildingId) && selectedApartmentIds.Contains(x.Id))
            .Select(x => new { x.BuildingId, x.Id, x.Number, x.Label }).ToListAsync(ct);
        available = available.Select(item =>
        {
            buildingDetails.TryGetValue(item.Context.BuildingId ?? "", out var buildingInfo);
            var apartmentInfo = apartmentDetails.FirstOrDefault(x =>
                x.BuildingId == item.Context.BuildingId && x.Id == item.Context.ApartmentId);
            return (item.Auth, Context: item.Context with
            {
                BuildingName = buildingInfo?.Name,
                BuildingNumber = buildingInfo?.BuildingNumber,
                ApartmentNumber = apartmentInfo?.Number,
                ApartmentLabel = apartmentInfo?.Label
            });
        }).ToArray();
    }

    if (available.Length != 1)
    {
        var contexts = available.Select(x => x.Context).Distinct().ToArray();
        return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, contexts[0], contexts, true));
    }

    var (identity, selected) = available[0];
    if (string.IsNullOrWhiteSpace(selected.BuildingId) ||
        (selected.Role == "resident" && string.IsNullOrWhiteSpace(selected.ApartmentId)))
        return Results.Problem(title: "Context incomplete", statusCode: StatusCodes.Status403Forbidden);

    identity.BuildingIds = selected.BuildingId is null ? [] : [selected.BuildingId];
    identity.ApartmentId = selected.ApartmentId;
    var tenant = await auth.ResolveTenantAsync(identity, ct);
    if (!tenant.Valid) return Results.Problem(title: "Context unavailable", statusCode: StatusCodes.Status403Forbidden);
    identity.TenantId = tenant.TenantId;
    selected = selected with { TenantId = tenant.TenantId };

    if (!identity.UsesTargetIdentity || string.IsNullOrWhiteSpace(identity.SecurityStamp) || string.IsNullOrWhiteSpace(identity.Uid))
        return Results.Problem(title: "Identity validation failed", statusCode: StatusCodes.Status403Forbidden);

    if ((identity.Role is "admin" or "building-admin") && await twoFactor.IsEnabledAsync(identity.Uid, ct))
    {
        var challengeToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        await mfaChallenges.CreateAsync(identity, selected, request.DeviceId, challengeToken,
            DateTimeOffset.UtcNow.AddMinutes(5), ct);
        return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, selected,
            [selected], RequiresContextSelection: false, RequiresMfa: true, MfaChallengeToken: challengeToken));
    }

    var pair = tokens.Create(identity, selected);
    await sessions.CreateAsync(identity, selected, request.DeviceId, pair.RefreshToken,
        DateTimeOffset.UtcNow.AddDays(refreshDays), ct);
    return Results.Ok(new MobileLoginResponse(pair.AccessToken, pair.RefreshToken, pair.ExpiresAtUtc, selected, [selected]));
}).RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/auth/mfa/verify", async (
    MobileMfaVerifyRequest request, MobileMfaChallengeStore challenges, TwoFactorService twoFactor,
    MobileAuthenticationService auth, MobileTokenIssuer tokens, MobileSessionStore sessions,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.ChallengeToken) || request.ChallengeToken.Length > 512 ||
        string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 32 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.Unauthorized();

    var challenge = await challenges.GetAndIncrementAttemptAsync(
        request.ChallengeToken, request.DeviceId, DateTimeOffset.UtcNow, ct);
    if (challenge is null || challenge.Role is not ("admin" or "building-admin" or "superadmin"))
        return Results.Unauthorized();

    var identity = challenge.ToAuthResult();
    if (!await auth.IsContextStillAuthorizedAsync(identity, ct))
    {
        await challenges.ConsumeAsync(challenge.ChallengeId, ct);
        return Results.Unauthorized();
    }
    var tenant = await auth.ResolveTenantAsync(identity, ct);
    if (!tenant.Valid || tenant.TenantId != challenge.TenantId)
    {
        await challenges.ConsumeAsync(challenge.ChallengeId, ct);
        return Results.Unauthorized();
    }

    if (!await twoFactor.VerifyAndConsumeAsync(identity.Uid!, request.Code.Trim(), ct))
        return Results.Unauthorized();

    if (!await auth.IsContextStillAuthorizedAsync(identity, ct) ||
        !await challenges.ConsumeAsync(challenge.ChallengeId, ct))
        return Results.Unauthorized();
    var tenantAfterMfa = await auth.ResolveTenantAsync(identity, ct);
    if (!tenantAfterMfa.Valid || tenantAfterMfa.TenantId != challenge.TenantId)
        return Results.Unauthorized();

    var context = challenge.ToContext();
    var mfaVerifiedAt = DateTimeOffset.UtcNow;
    var pair = tokens.Create(identity, context, mfaVerifiedAt);
    await sessions.CreateAsync(identity, context, request.DeviceId, pair.RefreshToken,
        DateTimeOffset.UtcNow.AddDays(refreshDays), ct, mfaVerifiedAt);
    return Results.Ok(new MobileLoginResponse(pair.AccessToken, pair.RefreshToken,
        pair.ExpiresAtUtc, context, [context]));
}).RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/auth/refresh", async (
    MobileRefreshRequest request, MobileSessionStore sessions, MobileTokenIssuer tokens,
    MobileAuthenticationService auth, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 512 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.Unauthorized();

    var stored = await sessions.RotateAsync(request.RefreshToken, request.DeviceId, DateTimeOffset.UtcNow, ct);
    if (stored is null) return Results.Unauthorized();
    var principalData = stored.ToAuthResult();
    if (!await auth.IsContextStillAuthorizedAsync(principalData, ct))
    {
        await sessions.RevokeAccountAsync(stored.AccountId, ct);
        return Results.Unauthorized();
    }
    var tenant = await auth.ResolveTenantAsync(principalData, ct);
    if (!tenant.Valid || tenant.TenantId != stored.TenantId)
    {
        await sessions.RevokeAccountAsync(stored.AccountId, ct);
        return Results.Unauthorized();
    }

    var context = ToContext(principalData, stored.BuildingId, stored.ApartmentId);
    var pair = tokens.Create(principalData, context, stored.MfaVerifiedAtUtc);
    await sessions.CompleteRotationAsync(stored, pair.RefreshToken, DateTimeOffset.UtcNow.AddDays(refreshDays), ct);
    return Results.Ok(new MobileRefreshResponse(pair.AccessToken, pair.RefreshToken, pair.ExpiresAtUtc));
}).RequireRateLimiting("mobile-refresh");

endpoints.MapPost("/api/v1/mobile/auth/logout", async (MobileLogoutRequest request, MobileSessionStore sessions, CancellationToken ct) =>
{
    if (!string.IsNullOrWhiteSpace(request.RefreshToken)) await sessions.RevokeAsync(request.RefreshToken, ct);
    return Results.NoContent();
});

endpoints.MapGet("/api/v1/mobile/me", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> dbFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var mustChangePin = false;
    if (Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        mustChangePin = await db.UserAccounts.AsNoTracking()
            .Where(account => account.AccountId == accountId)
            .Select(account => account.MustChangePin)
            .SingleOrDefaultAsync(ct);
    }
    return Results.Ok(new MobileMeResponse(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", user.Identity?.Name ?? "",
        user.FindFirstValue(ClaimTypes.Role) ?? "", user.FindFirstValue("building_id"),
        user.FindFirstValue("apartment_id"),
        Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ? tenantId : null,
        user.FindAll("perm").Select(x => x.Value).ToArray(),
        MustChangePin: mustChangePin));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/building-management/apartments/{apartmentId}/status", async (
    string apartmentId, MobileApartmentStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IServiceProvider services,
    TargetNotificationsService notifications, IAuditLogger audit, ILoggerFactory logger,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct))
        return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartment = building.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (apartment is null) return Results.NotFound();

    var action = request.Action?.Trim().ToLowerInvariant();
    var reason = request.Reason?.Trim();
    string auditAction;
    string title;
    string body;
    string notificationType;
    string icon;
    string severity;
    switch (action)
    {
        case "open" when apartment.Closed:
            apartment.Closed = false;
            apartment.OpenDate = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            apartment.CloseDate = null;
            auditAction = "apartment.opened"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_reopened"; icon = "info"; severity = "warning";
            break;
        case "close" when !apartment.Closed:
            apartment.Closed = true;
            apartment.CloseDate = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(reason))
                apartment.Notes = string.IsNullOrWhiteSpace(apartment.Notes) ? reason : $"{apartment.Notes}\n{reason}";
            var month = WalletService.CurrentMonthKey();
            var wallet = services.GetRequiredService<WalletService>();
            wallet.RecalculateDistribution(building, month);
            wallet.RecalculateRevenueDistribution(building, month);
            auditAction = "apartment.closed"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_closed"; icon = "info"; severity = "warning";
            break;
        case "disable" when !apartment.Disabled:
            apartment.Disabled = true; apartment.DisabledReason = reason ?? "";
            auditAction = "apartment.disabled"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_disabled"; icon = "info"; severity = "warning";
            break;
        case "enable" when apartment.Disabled:
            apartment.Disabled = false; apartment.DisabledReason = "";
            auditAction = "apartment.enabled"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_enabled"; icon = "info"; severity = "info";
            break;
        case "open" or "close" or "disable" or "enable":
            return Results.Conflict(new { error = "apartment_state_unchanged" });
        default:
            return Results.BadRequest(new { error = "invalid_apartment_action" });
    }

    await buildings.SaveFullAsync(building);
    try { await notifications.CreateResidentDepositNoticeAsync(building.Id, apartment.Id, title, body, ct, notificationType, icon); }
    catch (Exception ex) { logger.CreateLogger("MobileApartmentStatus").LogError(ex, "Mobile apartment status notification failed for {BuildingId}/{ApartmentId}", building.Id, apartment.Id); }
    await audit.LogAsync(auditAction, building.Id, apartment.Id,
        user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
        new { aptNumber = apartment.Number, aptOwner = apartment.Owner, reason = reason ?? "" }, severity);
    return Results.Ok(new { apartmentId = apartment.Id, isClosed = apartment.Closed, isDisabled = apartment.Disabled, disabledReason = apartment.DisabledReason });
}).RequireAuthorization("MobileBearer");
endpoints.MapPut("/api/v1/mobile/building-management/apartments/{apartmentId}", async (
    string apartmentId, MobileApartmentUpdateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Owner) || request.Owner.Trim().Length > 160 ||
        (request.Label?.Length ?? 0) > 120 || request.MonthlyFee < 0 || request.MonthlyFee > 100000000 ||
        (request.Notes?.Length ?? 0) > 2000 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_apartment_data" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartment = building.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (apartment is null) return Results.NotFound();
    try
    {
        await buildings.UpdateApartmentAsync(buildingId, apartmentId, request.Owner.Trim(),
            request.Label?.Trim() ?? "", apartment.Phone, "", request.MonthlyFee,
            request.Notes ?? "", request.Email);
        await audit.LogAsync("apartment.updated", buildingId, apartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
            new { aptNumber = apartment.Number, aptOwner = request.Owner.Trim() }, "info");
        return Results.Ok(new { apartmentId, updated = true });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/building-management", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct))
        return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();

    var floorLabels = building.Floors.ToDictionary(floor => floor.Id, floor => floor.Label);
    var floors = building.Floors.OrderBy(floor => floor.Order)
        .Select(floor => new MobileFloorManagementDto(floor.Id, floor.Label, floor.Order,
            building.Apartments.Count(apartment => apartment.FloorId == floor.Id), floor.Deleted))
        .ToArray();
    var apartments = building.Apartments
        .OrderBy(apartment => building.Floors.FirstOrDefault(floor => floor.Id == apartment.FloorId)?.Order ?? int.MaxValue)
        .ThenBy(apartment => apartment.Number)
        .Select(apartment => new MobileApartmentManagementDto(
            apartment.Id, apartment.FloorId, floorLabels.GetValueOrDefault(apartment.FloorId, ""),
            apartment.Number, apartment.Label, apartment.Owner, apartment.Phone,
            apartment.MonthlyFee, apartment.Closed, apartment.Disabled, apartment.DisabledReason, apartment.Email, apartment.Notes, apartment.Deleted))
        .ToArray();

    return Results.Ok(new MobileBuildingManagementResponse(
        building.Id, building.Name, building.BuildingNumber, floors, apartments));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/floors", async (
    MobileSuperAdminFloorCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var label = request.Label?.Trim();
    if (string.IsNullOrWhiteSpace(label) || label.Length > 80)
        return Results.BadRequest(new { error = "invalid_floor_label" });
    var (floorId, _) = await buildings.AddFloorAsync(buildingId, label, []);
    await audit.LogAsync("floor.created", buildingId, null, user.FindFirstValue(ClaimTypes.NameIdentifier),
        "admin", new { floorId, label }, "info");
    return Results.Ok(new { floorId, label });
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/building-management/apartments/{apartmentId}", async (
    string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.DeleteApartmentAsync(buildingId, apartmentId, actorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    await residents.SetApartmentAccessAsync(buildingId, apartmentId, true, "Apartment deleted from mobile", actorId);
    await audit.LogAsync("apartment.deleted", buildingId, apartmentId, actorId, "admin", null, "warning");
    return Results.Ok(new { apartmentId, deleted = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/apartments/{apartmentId}/restore", async (
    string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.RestoreApartmentAsync(buildingId, apartmentId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    await residents.SetApartmentAccessAsync(buildingId, apartmentId, false, "Apartment restored from mobile", actorId);
    await audit.LogAsync("apartment.restored", buildingId, apartmentId, actorId, "admin", null, "info");
    return Results.Ok(new { apartmentId, restored = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/building-management/floors/{floorId}", async (
    string floorId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartmentIds = building.Apartments.Where(item => item.FloorId == floorId).Select(item => item.Id).ToList();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.DeleteFloorAsync(buildingId, floorId, actorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    foreach (var apartmentId in apartmentIds)
        await residents.SetApartmentAccessAsync(buildingId, apartmentId, true, "Floor deleted from mobile", actorId);
    await audit.LogAsync("floor.deleted", buildingId, null, actorId, "admin", new { floorId }, "warning");
    return Results.Ok(new { floorId, deleted = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/floors/{floorId}/restore", async (
    string floorId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartmentIds = building.Apartments.Where(item => item.FloorId == floorId).Select(item => item.Id).ToList();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.RestoreFloorAsync(buildingId, floorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    foreach (var apartmentId in apartmentIds)
        await residents.SetApartmentAccessAsync(buildingId, apartmentId, false, "Floor restored from mobile", actorId);
    await audit.LogAsync("floor.restored", buildingId, null, actorId, "admin", new { floorId }, "info");
    return Results.Ok(new { floorId, restored = true });
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/admin/residents", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] ResidentsService residents,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var items = await residents.GetByBuildingAsync(buildingId);
    return Results.Ok(new MobileResidentsResponse(items.Select(item => new MobileResidentManagementDto(
        item.Id, item.ApartmentId, item.Name, item.Phone, item.Whatsapp, item.Email,
        item.IsPrimary, item.IsOwner, item.IsActive, item.IsDisabled, item.DisabledReason, item.AccountStatus)).ToArray()));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/admin/residents", async (
    MobileResidentCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.ApartmentId) || string.IsNullOrWhiteSpace(request.Name) ||
        request.Name.Trim().Length < 2 || request.Name.Length > 160 || (request.Phone?.Length ?? 0) > 40 ||
        (request.Whatsapp?.Length ?? 0) > 40 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_resident_data" });
    try
    {
        var id = await residents.CreateAsync(buildingId, request.ApartmentId, request.Name,
            request.Phone ?? "", request.Whatsapp ?? request.Phone ?? "", request.Email, request.IsPrimary,
            request.IsOwner, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin",
            request.ExistingPersonId, createLoginAccount: true);
        var created = await residents.GetByIdAsync(id.ToString("D"));
        return created is null ? Results.Problem(statusCode: 500) : Results.Ok(new MobileResidentManagementDto(
                created.Id, created.ApartmentId, created.Name, created.Phone, created.Whatsapp,
                created.Email, created.IsPrimary, created.IsOwner, created.IsActive,
                created.IsDisabled, created.DisabledReason, created.AccountStatus));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/admin/residents/{id}", async (
    string id, MobileResidentUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length < 2 || request.Name.Length > 160 ||
        (request.Phone?.Length ?? 0) > 40 || (request.Whatsapp?.Length ?? 0) > 40 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_resident_data" });
    await residents.UpdateAsync(id, request.Name, request.Phone ?? "", request.Whatsapp ?? request.Phone ?? "",
        request.Email, request.IsPrimary, request.IsOwner,
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
    var updated = await residents.GetByIdAsync(id);
    return updated is null ? Results.NotFound() : Results.Ok(new MobileResidentManagementDto(
        updated.Id, updated.ApartmentId, updated.Name, updated.Phone, updated.Whatsapp,
        updated.Email, updated.IsPrimary, updated.IsOwner, updated.IsActive,
        updated.IsDisabled, updated.DisabledReason, updated.AccountStatus));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/admin/residents/{id}/move", async (
    string id, MobileResidentMoveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.TargetApartmentId) || request.TargetApartmentId.Length > 128) return Results.BadRequest(new { error = "invalid_target_apartment" });
    try
    {
        var newId = await residents.MoveAsync(id, request.TargetApartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
        return Results.Ok(new { residentId = newId.ToString("D"), apartmentId = request.TargetApartmentId });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/admin/residents/{id}/status", async (
    string id, MobileResidentStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    var action = request.Action?.Trim().ToLowerInvariant();
    if (action is not ("enable" or "disable")) return Results.BadRequest(new { error = "invalid_resident_action" });
    if ((request.Reason?.Length ?? 0) > 500) return Results.BadRequest(new { error = "reason_too_long" });
    if (resident.AccountStatus != 1) return Results.Conflict(new { error = "resident_account_requires_verified_enrollment_or_review" });
    await residents.SetDisabledAsync(id, action == "disable", request.Reason,
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
    var updated = await residents.GetByIdAsync(id);
    return updated is null ? Results.NotFound() : Results.Ok(new MobileResidentManagementDto(
        updated.Id, updated.ApartmentId, updated.Name, updated.Phone, updated.Whatsapp,
        updated.Email, updated.IsPrimary, updated.IsOwner, updated.IsActive,
        updated.IsDisabled, updated.DisabledReason, updated.AccountStatus));
}).RequireAuthorization("MobileBearer");
// Mobile DVR and camera management. All resources are scoped to the authenticated building.
endpoints.MapGet("/api/v1/mobile/media/dvrs", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, DvrService dvrs, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var items = await dvrs.GetByBuildingAsync(buildingId);
    return Results.Ok(new MobileDvrDevicesResponse(items.Select(device => new MobileDvrDeviceDto(
        device.Id, device.BuildingId, device.Name, device.IpAddress, device.Port, device.Brand,
        device.Username, device.IsActive, device.Cameras.Select(camera => new MobileCameraDto(
            camera.Id, camera.Name, camera.Channel, camera.RtspPath, camera.IsActive)).ToArray())).ToArray()));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/media/dvrs", async (
    MobileDvrCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    DvrService dvrs, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        !DvrNetworkPolicy.IsAllowedEndpoint(request.IpAddress, request.Port) ||
        (request.Brand?.Length ?? 0) > 60 || (request.Username?.Length ?? 0) > 120 ||
        (request.Password?.Length ?? 0) > 512)
        return Results.BadRequest(new { error = "invalid_dvr_data" });
    try
    {
        var id = await dvrs.CreateAsync(buildingId, request.Name, request.IpAddress, request.Port,
            request.Brand, request.Username, request.Password);
        var created = await dvrs.GetByIdAsync(id);
        if (created is null) return Results.Problem(statusCode: 500);
        return Results.Ok(new MobileDvrDeviceDto(created.Id, created.BuildingId, created.Name,
            created.IpAddress, created.Port, created.Brand, created.Username, created.IsActive,
            created.Cameras.Select(camera => new MobileCameraDto(camera.Id, camera.Name,
                camera.Channel, camera.RtspPath, camera.IsActive)).ToArray()));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/media/dvrs/{id}", async (
    string id, MobileDvrUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    DvrService dvrs, MediaMtxService media, ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var existing = await dvrs.GetByIdAsync(id);
    if (existing is null || !string.Equals(existing.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        !DvrNetworkPolicy.IsAllowedEndpoint(request.IpAddress, request.Port) ||
        (request.Brand?.Length ?? 0) > 60 || (request.Username?.Length ?? 0) > 120 ||
        (request.NewPassword?.Length ?? 0) > 512)
        return Results.BadRequest(new { error = "invalid_dvr_data" });
    try
    {
        await dvrs.UpdateAsync(id, request.Name, request.IpAddress, request.Port, request.Brand,
            request.Username, request.NewPassword, request.IsActive);
        var updated = await dvrs.GetByIdAsync(id);
        if (updated is null) return Results.NotFound();
        var mediaSynced = true;
        if (!updated.IsActive)
        {
            foreach (var camera in updated.Cameras)
                if (!await media.DeletePathAsync($"cam_{camera.Id}")) mediaSynced = false;
        }
        else if (updated.Cameras.Any(camera => camera.IsActive))
        {
            try
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                foreach (var camera in updated.Cameras.Where(camera => camera.IsActive))
                {
                    var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                        ? MediaMtxService.GetDefaultRtspPath(updated.Brand, camera.Channel) : camera.RtspPath;
                    var source = MediaMtxService.BuildRtspUrl(updated.IpAddress, updated.Port,
                        updated.Username, password, path);
                    if (!await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source)) mediaSynced = false;
                }
            }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("MobileDvr").LogWarning(ex,
                    "Mobile DVR stream reconciliation failed for {DvrId}", id);
                mediaSynced = false;
            }
        }
        var dto = new MobileDvrDeviceDto(updated.Id, updated.BuildingId, updated.Name,
            updated.IpAddress, updated.Port, updated.Brand, updated.Username, updated.IsActive,
            updated.Cameras.Select(camera => new MobileCameraDto(camera.Id, camera.Name,
                camera.Channel, camera.RtspPath, camera.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "saved" : "saved_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (KeyNotFoundException) { return Results.NotFound(); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/media/dvrs/{id}/cameras", async (
    string id, MobileCameraCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    DvrService dvrs, MediaMtxService media, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var device = await dvrs.GetByIdAsync(id);
    if (device is null || !string.Equals(device.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        request.Channel is < 1 or > 256 || (request.RtspPath?.Length ?? 0) > 256 ||
        !DvrNetworkPolicy.IsSafeRelativeRtspPath(request.RtspPath))
        return Results.BadRequest(new { error = "invalid_camera_data" });
    try
    {
        var cameraId = await dvrs.AddCameraAsync(id, request.Name, request.Channel, request.RtspPath ?? "");
        var updated = await dvrs.GetByIdAsync(id);
        var camera = updated?.Cameras.SingleOrDefault(item => item.Id == cameraId);
        if (updated is null || camera is null) return Results.Problem(statusCode: 500);
        var mediaSynced = true;
        if (updated.IsActive)
        {
            try
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                    ? MediaMtxService.GetDefaultRtspPath(updated.Brand, camera.Channel) : camera.RtspPath;
                var source = MediaMtxService.BuildRtspUrl(updated.IpAddress, updated.Port,
                    updated.Username, password, path);
                mediaSynced = await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source);
            }
            catch { mediaSynced = false; }
        }
        var dto = new MobileDvrDeviceDto(updated.Id, updated.BuildingId, updated.Name,
            updated.IpAddress, updated.Port, updated.Brand, updated.Username, updated.IsActive,
            updated.Cameras.Select(item => new MobileCameraDto(item.Id, item.Name,
                item.Channel, item.RtspPath, item.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "camera_added" : "camera_added_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/media/dvrs/{id}/cameras/{cameraId}", async (
    string id, string cameraId, MobileCameraUpdateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, DvrService dvrs, MediaMtxService media,
    ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var cameraRecord = await dvrs.GetCameraAsync(cameraId);
    if (cameraRecord is null ||
        !string.Equals(cameraRecord.Value.Device.BuildingId, buildingId, StringComparison.Ordinal) ||
        !string.Equals(cameraRecord.Value.Device.Id, id, StringComparison.Ordinal))
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        request.Channel is < 1 or > 256 || (request.RtspPath?.Length ?? 0) > 256 ||
        !DvrNetworkPolicy.IsSafeRelativeRtspPath(request.RtspPath))
        return Results.BadRequest(new { error = "invalid_camera_data" });

    try
    {
        if (!await dvrs.UpdateCameraAsync(cameraId, id, request.Name, request.Channel,
            request.RtspPath ?? "", request.IsActive))
            return Results.NotFound();

        var updated = await dvrs.GetCameraAsync(cameraId);
        if (updated is null) return Results.NotFound();
        var device = updated.Value.Device;
        var camera = updated.Value.Camera;
        var mediaSynced = true;
        try
        {
            if (!device.IsActive || !camera.IsActive)
            {
                mediaSynced = await media.DeletePathAsync($"cam_{camera.Id}");
            }
            else
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                    ? MediaMtxService.GetDefaultRtspPath(device.Brand, camera.Channel) : camera.RtspPath;
                var source = MediaMtxService.BuildRtspUrl(device.IpAddress, device.Port,
                    device.Username, password, path);
                mediaSynced = await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source);
            }
        }
        catch (Exception ex)
        {
            loggerFactory.CreateLogger("MobileCamera").LogWarning(ex,
                "Mobile camera stream reconciliation failed for {CameraId}", cameraId);
            mediaSynced = false;
        }

        var fullDevice = await dvrs.GetByIdAsync(id);
        if (fullDevice is null) return Results.NotFound();
        var dto = new MobileDvrDeviceDto(fullDevice.Id, fullDevice.BuildingId, fullDevice.Name,
            fullDevice.IpAddress, fullDevice.Port, fullDevice.Brand, fullDevice.Username, fullDevice.IsActive,
            fullDevice.Cameras.Select(item => new MobileCameraDto(item.Id, item.Name,
                item.Channel, item.RtspPath, item.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "camera_updated" : "camera_updated_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/media/dvrs/{id}/cameras/{cameraId}", async (
    string id, string cameraId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    DvrService dvrs, MediaMtxService media, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var camera = await dvrs.GetCameraAsync(cameraId);
    if (camera is null || !string.Equals(camera.Value.Device.BuildingId, buildingId, StringComparison.Ordinal) ||
        !string.Equals(camera.Value.Device.Id, id, StringComparison.Ordinal)) return Results.NotFound();
    if (!await dvrs.DeleteCameraAsync(cameraId, id)) return Results.NotFound();
    var mediaRemoved = await media.DeletePathAsync($"cam_{cameraId}");
    return Results.Ok(new { success = true, mediaRemoved });
}).RequireAuthorization("MobileBearer");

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

endpoints.MapGet("/api/v1/mobile/superadmin/accounts", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, HttpResponse response,
    string? search, string? role, string? status, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    response.Headers["Referrer-Policy"] = "no-referrer";
    search = string.IsNullOrWhiteSpace(search) ? null : search.Trim()[..Math.Min(search.Trim().Length, 128)];
    role = role is "resident" or "admin" or "building-admin" or "superadmin" ? role : null;
    status = status is "active" or "inactive" ? status : null;
    var result = await accounts.GetPageAsync(search, role, status, page, pageSize, ct);
    var items = result.Rows.Select(row => new MobileSuperAdminAccountDto(
        row.AccountId, row.PersonId, row.Name, row.Phone, row.Email, row.Roles,
        row.RoleContexts, row.AccountStatus, row.StatusLabel, row.MustChangePin,
        row.IsArchived, row.IsDuplicatePhone, row.ActiveRoleCount, row.CanManagePin,
        row.RequiresIdentityVerificationForPin, row.CanChangeStatus, row.LastLoginAtUtc)).ToArray();
    return Results.Ok(new MobileSuperAdminAccountsResponse(items, result.Total, result.Page,
        result.PageSize, result.TotalPages, result.TotalAccounts, result.ActiveAccounts,
        result.InactiveAccounts, result.DuplicatePhoneAccounts, result.AccountsWithoutActiveRole));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/accounts/{accountId:guid}/status", async (
    Guid accountId, MobileAccountStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    var result = await accounts.SetManagedAccountStatusAsync(accountId, request.Activate,
        actorId, request.IdentityVerified, ct);
    return Results.Ok(new MobileAccountMutationResponse(result.Success, result.Message));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/accounts/{accountId:guid}/reset-pin", async (
    Guid accountId, MobileAccountPinResetRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, [FromServices] IPasswordHasher hasher,
    HttpResponse response, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    var result = await accounts.ResetManagedAccountPinAsync(accountId, actorId, hasher,
        request.IdentityVerified, ct);
    if (!result.Success) return Results.Ok(new MobileAccountMutationResponse(false, result.Message));
    if (string.IsNullOrWhiteSpace(result.TemporaryPin)) return Results.Problem(statusCode: 500);
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    response.Headers["Referrer-Policy"] = "no-referrer";
    return Results.Ok(new MobileAccountMutationResponse(true, result.Message, result.TemporaryPin));
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapGet("/api/v1/mobile/superadmin/admins", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] AdminManagementService admins,
    string? buildingId, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var rows = await admins.GetAdminsAsync(string.IsNullOrWhiteSpace(buildingId) ? null : buildingId.Trim());
    var items = rows.Select(row => new MobileManagedAdminDto(row.Uid, row.Name, row.Phone,
        row.BuildingIds, row.IsActive, row.Permissions, row.CreatedAt)).ToArray();
    return Results.Ok(new MobileManagedAdminsResponse(items, items.Length));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/admins", async (
    MobileManagedAdminCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 160 ||
        string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrWhiteSpace(request.BuildingId) ||
        (!request.LinkExistingResident && !ValidMobileAdminPin(request.Pin)) ||
        request.Permissions is null || request.Permissions.Any(permission => !AdminPermissions.All.Contains(permission, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "invalid_admin_data" });
    try
    {
        var id = await admins.CreateAdminAsync(request.Name, request.Phone, request.BuildingId,
            request.Pin ?? "", request.Permissions.ToList(), actorId, request.LinkExistingResident);
        return Results.Created($"/api/v1/mobile/superadmin/admins/{id}", new MobileManagedAdminMutationResponse(true, "تم إنشاء حساب المسؤول.", id));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest(new { error = "invalid_admin_data" });
    }
    catch (InvalidOperationException)
    {
        return Results.Conflict(new { error = "admin_creation_conflict" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/superadmin/admins/{accountId:guid}", async (
    Guid accountId, MobileManagedAdminUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 160 ||
        string.IsNullOrWhiteSpace(request.Phone) || request.Permissions is null ||
        request.Permissions.Any(permission => !AdminPermissions.All.Contains(permission, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "invalid_admin_data" });
    try
    {
        await admins.UpdateAdminAsync(accountId.ToString("D"), request.Name, request.Phone,
            request.Permissions.ToList(), request.IsActive, actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, "تم تحديث بيانات وصلاحيات المسؤول.", accountId.ToString("D")));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest(new { error = "invalid_admin_data" });
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/admins/{accountId:guid}/status", async (
    Guid accountId, MobileManagedAdminStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    try
    {
        if (request.Activate) await admins.ActivateAsync(accountId.ToString("D"), actorId);
        else await admins.DeactivateAsync(accountId.ToString("D"), actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, request.Activate ? "تم تفعيل المسؤول." : "تم إيقاف المسؤول.", accountId.ToString("D")));
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/admins/{accountId:guid}/change-pin", async (
    Guid accountId, MobileManagedAdminPinRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (!ValidMobileAdminPin(request.NewPin)) return Results.BadRequest(new { error = "invalid_pin" });
    try
    {
        await admins.ChangePinAsync(accountId.ToString("D"), request.NewPin, actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, "تم تغيير PIN المسؤول.", accountId.ToString("D")));
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapDelete("/api/v1/mobile/superadmin/admins/{accountId:guid}", async (
    Guid accountId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    try
    {
        await admins.DeleteAsync(accountId.ToString("D"), actorId);
        return Results.NoContent();
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");

static bool ValidMobileAdminPin(string? pin) =>
    !string.IsNullOrWhiteSpace(pin) && pin.Length is >= 4 and <= 12 && pin.All(char.IsDigit);

endpoints.MapPost("/api/v1/mobile/superadmin/buildings", async (
    MobileSuperAdminBuildingCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var name = request.Name?.Trim();
    var whatsapp = request.AdminWhatsapp?.Trim();
    var buildingNumber = request.BuildingNumber?.Trim();
    if (string.IsNullOrWhiteSpace(name) || name.Length is < 2 or > 100 ||
        string.IsNullOrWhiteSpace(whatsapp) || !System.Text.RegularExpressions.Regex.IsMatch(whatsapp, @"^\+?\d{7,20}$") ||
        (!string.IsNullOrWhiteSpace(buildingNumber) && !System.Text.RegularExpressions.Regex.IsMatch(buildingNumber, @"^BLD-\d{3}$")) ||
        (request.LogoUrl?.Length ?? 0) > 2048)
        return Results.BadRequest(new { error = "invalid_building_data" });
    try
    {
        var created = await buildings.CreateAsync(name, "", whatsapp, request.LogoUrl?.Trim(),
            string.IsNullOrWhiteSpace(buildingNumber) ? null : buildingNumber,
            request.AddDefaultExpenseCategories, request.AddDefaultRevenueCategories);
        await audit.LogAsync("building.created", created.Id, null,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { created.BuildingNumber, Name = name }, "info");
        return Results.Created($"/api/v1/mobile/superadmin/buildings/{created.Id}",
            new MobileSuperAdminBuildingCreateResponse(created.Id, created.BuildingNumber, name));
    }
    catch (InvalidOperationException)
    {
        return Results.Conflict(new { error = "building_number_already_exists" });
    }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/superadmin/buildings", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var result = await buildings.GetSummariesPagedAsync(Math.Max(1, page), Math.Clamp(pageSize, 1, 50));
    var items = result.Items.Select(building => new MobileSuperAdminBuildingSummary(
        building.Id, building.BuildingNumber, building.Name, building.FloorsCount,
        building.ApartmentsCount, building.AdminWhatsapp)).ToArray();
    return Results.Ok(new MobileSuperAdminBuildingsResponse(items, result.TotalItems,
        result.CurrentPage, result.PageSize, result.TotalPages));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/buildings/{buildingId}", async (
    string buildingId, ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var floorLabels = building.Floors.ToDictionary(floor => floor.Id, floor => floor.Label);
    var floors = building.Floors.OrderBy(floor => floor.Order)
        .Select(floor => new MobileFloorManagementDto(floor.Id, floor.Label, floor.Order,
            building.Apartments.Count(apartment => apartment.FloorId == floor.Id))).ToArray();
    var apartments = building.Apartments.OrderBy(apartment => floorLabels.GetValueOrDefault(apartment.FloorId, ""))
        .ThenBy(apartment => apartment.Number)
        .Select(apartment => new MobileApartmentManagementDto(apartment.Id, apartment.FloorId,
            floorLabels.GetValueOrDefault(apartment.FloorId, ""), apartment.Number, apartment.Label,
            apartment.Owner, apartment.Phone, apartment.MonthlyFee, apartment.Closed,
            apartment.Disabled, apartment.DisabledReason, apartment.Email, apartment.Notes)).ToArray();
    return Results.Ok(new MobileBuildingManagementResponse(building.Id, building.Name,
        building.BuildingNumber, floors, apartments));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/buildings/{buildingId}/floors", async (
    string buildingId, MobileSuperAdminFloorCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var label = request.Label?.Trim();
    if (string.IsNullOrWhiteSpace(label) || label.Length > 80) return Results.BadRequest(new { error = "invalid_floor_label" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    try
    {
        var (floorId, _) = await buildings.AddFloorAsync(buildingId, label, []);
        await audit.LogAsync("floor.created", buildingId, null,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin", new { floorId, label }, "info");
        return Results.Ok(new { floorId, label });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/buildings/{buildingId}/apartments", async (
    string buildingId, MobileSuperAdminApartmentCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.FloorId) || request.FloorId.Length > 128) return Results.BadRequest(new { error = "invalid_floor_id" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    if (!building.Floors.Any(floor => floor.Id == request.FloorId)) return Results.NotFound();
    try
    {
        await buildings.AddApartmentAsync(buildingId, request.FloorId, "", "");
        var updated = await buildings.GetByIdAsync(buildingId);
        var apartment = updated?.Apartments.OrderByDescending(item => item.Number).FirstOrDefault();
        if (apartment is null) return Results.Problem(statusCode: 500);
        await audit.LogAsync("apartment.created", buildingId, apartment.Id,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { apartmentId = apartment.Id, aptNumber = apartment.Number, floorId = apartment.FloorId }, "info");
        return Results.Ok(new { apartment.Id, apartment.Number, apartment.FloorId });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
    catch (InvalidOperationException) { return Results.NotFound(); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/superadmin/buildings/{buildingId}/apartments/{apartmentId}", async (
    string buildingId, string apartmentId, MobileSuperAdminApartmentUpdateRequest request,
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Owner) || request.Owner.Trim().Length > 160 ||
        (request.Label?.Length ?? 0) > 120 || request.MonthlyFee < 0 || request.MonthlyFee > 100000000 ||
        (request.Notes?.Length ?? 0) > 2000 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_apartment_data" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartment = building.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (apartment is null) return Results.NotFound();
    try
    {
        await buildings.UpdateApartmentAsync(buildingId, apartmentId, request.Owner.Trim(),
            request.Label?.Trim() ?? "", apartment.Phone, "", request.MonthlyFee,
            request.Notes ?? "", request.Email);
        await audit.LogAsync("apartment.updated", buildingId, apartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { aptNumber = apartment.Number, owner = request.Owner.Trim() }, "info");
        return Results.Ok(new { apartmentId, updated = true });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/superadmin/demo-requests", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    HttpResponse response, byte? status, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (status.HasValue && !Enum.IsDefined((DemoRequestStatus)status.Value))
        return Results.BadRequest(new { error = "invalid_demo_request_status" });
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    await using var db = await factory.CreateDbContextAsync(ct);
    var query = db.DemoRequests.AsNoTracking();
    if (status.HasValue) query = query.Where(item => item.Status == (DemoRequestStatus)status.Value);
    var safePage = Math.Clamp(page, 1, 10000);
    var safePageSize = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, 50);
    var total = await query.CountAsync(ct);
    var items = await query.OrderBy(item => item.Status).ThenByDescending(item => item.SubmittedAtUtc)
        .Skip((safePage - 1) * safePageSize).Take(safePageSize)
        .Select(item => new MobileDemoRequestDto(item.DemoRequestId, item.Name, item.Organization,
            item.Email, item.Phone, item.BuildingCountRange, item.Message, (byte)item.Status, item.SubmittedAtUtc))
        .ToArrayAsync(ct);
    return Results.Ok(new MobileDemoRequestsResponse(items, total, safePage, safePageSize));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/demo-requests/{id:guid}/status", async (
    Guid id, MobileDemoRequestStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Enum.IsDefined((DemoRequestStatus)request.Status))
        return Results.BadRequest(new { error = "invalid_demo_request_status" });
    await using var db = await factory.CreateDbContextAsync(ct);
    var item = await db.DemoRequests.SingleOrDefaultAsync(value => value.DemoRequestId == id, ct);
    if (item is null) return Results.NotFound();
    item.Status = (DemoRequestStatus)request.Status;
    item.UpdatedAtUtc = DateTime.UtcNow;
    try { await db.SaveChangesAsync(ct); }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "demo_request_changed_retry" }); }
    await audit.LogAsync("saas.demo-request.status-updated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { item.DemoRequestId, Status = item.Status.ToString() });
    return Results.Ok(new { id, status = (byte)item.Status, updated = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/payments", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    HttpResponse response, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    await using var db = await factory.CreateDbContextAsync(ct);
    var items = await (
        from payment in db.ManualPayments.AsNoTracking()
        join tenant in db.Tenants.AsNoTracking() on payment.TenantId equals tenant.TenantId
        join proof in db.PaymentProofs.AsNoTracking() on payment.PaymentId equals proof.PaymentId into proofRows
        from proof in proofRows.DefaultIfEmpty()
        where payment.Status == ManualPaymentStatus.PendingReview
        orderby payment.SubmittedAtUtc
        select new MobileSaasPaymentDto(payment.PaymentId, tenant.Name, tenant.TenantKey, payment.Amount,
            payment.CurrencyCode, payment.Method.ToString(), payment.RequestedBillingCycle.ToString(),
            payment.ExternalReference ?? "", payment.SubmittedAtUtc, proof != null))
        .Take(200).ToListAsync(ct);
    return Results.Ok(new MobileSaasPaymentsResponse(items));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/payments/{id:guid}/review", async (
    Guid id, MobileSaasPaymentReviewRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantBillingService billing, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    if ((request.ReviewNotes?.Length ?? 0) > 1000)
        return Results.BadRequest(new { error = "review_notes_too_long" });
    var result = await billing.ReviewPaymentAsync(id, actorId, request.Approve, request.ReviewNotes, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "payment_review_failed" });
    await audit.LogAsync(request.Approve ? "saas.payment.approved" : "saas.payment.rejected",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { paymentId = id, approve = request.Approve },
        severity: request.Approve ? "info" : "warning");
    return Results.Ok(new { paymentId = id, approved = request.Approve });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/payments/{id:guid}/proof", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, TenantBillingService billing, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var proofId = await db.PaymentProofs.AsNoTracking()
        .Where(item => item.PaymentId == id)
        .Select(item => (Guid?)item.PaymentProofId).SingleOrDefaultAsync(ct);
    if (!proofId.HasValue) return Results.NotFound();
    var proof = await billing.GetProofDownloadAsync(proofId.Value, null, null, true, ct);
    if (proof is null) return Results.NotFound();
    var bytes = await File.ReadAllBytesAsync(proof.FilePath, ct);
    return Results.File(bytes, proof.ContentType, proof.DownloadName);
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/audit", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IAuditLogger audit,
    string? action, string? severity, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var safePage = Math.Clamp(page <= 0 ? 1 : page, 1, 10000);
    var safePageSize = Math.Clamp(pageSize <= 0 ? 25 : pageSize, 1, 50);
    var result = await audit.QueryPageAsync(null, null, null, null, null,
        string.IsNullOrWhiteSpace(action) ? null : action.Trim(),
        string.IsNullOrWhiteSpace(severity) ? null : severity.Trim(),
        safePage, safePageSize);
    var items = result.Items.Select(item => new MobileAuditEntryDto(
        item.Id, item.Action, item.Severity, item.BuildingId, item.ApartmentId,
        item.UserId, item.UserRole,
        item.CreatedAt.HasValue ? new DateTimeOffset(item.CreatedAt.Value, TimeSpan.Zero) : null,
        item.Details ?? "")).ToArray();
    return Results.Ok(new MobileAuditPageResponse(items, result.TotalItems, result.CurrentPage,
        result.PageSize, result.TotalPages));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/media/cameras/{cameraId}/hls", async (
    string cameraId, ClaimsPrincipal user, MobileRequestAuthorizer access, DvrService dvrs,
    MobileStreamTokenService streamTokens, IConfiguration configuration, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var record = await dvrs.GetCameraAsync(cameraId);
    var camera = record?.Camera;
    var device = record?.Device;
    if (camera is null || device is null || !camera.IsActive || !device.IsActive) return Results.NotFound();
    var buildingId = user.FindFirstValue("building_id");
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(buildingId, camera.BuildingId, StringComparison.Ordinal)) return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(configuration["MediaMtx:HlsBaseUrl"]))
        return Results.Problem(title: "camera-stream-not-configured", statusCode: StatusCodes.Status503ServiceUnavailable);
    var token = streamTokens.Create(camera.Id, TimeSpan.FromMinutes(30));
    return Results.Ok(new MobileCameraHlsResponse(camera.Id, camera.Name,
        "/api/v1/mobile/media/stream?token=" + Uri.EscapeDataString(token) + "&resource=index.m3u8"));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/media/stream", async (
    string token, string resource, MobileStreamTokenService streamTokens,
    IHttpClientFactory httpClientFactory, IConfiguration configuration, CancellationToken ct) =>
{
    if (!streamTokens.TryValidate(token, out var cameraId)) return Results.Unauthorized();
    if (!HlsStreamResourcePolicy.TryNormalize(resource, out var normalized))
        return Results.BadRequest(new { error = "invalid-stream-resource" });
    var configured = configuration["MediaMtx:HlsBaseUrl"];
    if (string.IsNullOrWhiteSpace(configured) ||
        !Uri.TryCreate(configured.TrimEnd('/') + "/", UriKind.Absolute, out var hlsBase))
        return Results.Problem(title: "camera-stream-not-configured", statusCode: StatusCodes.Status503ServiceUnavailable);

    var streamDirectory = new Uri(hlsBase, $"cam_{cameraId}/");
    var upstreamUri = new Uri(streamDirectory, normalized);
    if (!upstreamUri.AbsoluteUri.StartsWith(streamDirectory.AbsoluteUri, StringComparison.Ordinal))
        return Results.BadRequest(new { error = "invalid-stream-resource" });

    using var http = httpClientFactory.CreateClient();
    using var upstream = await http.GetAsync(upstreamUri, HttpCompletionOption.ResponseHeadersRead, ct);
    if (!upstream.IsSuccessStatusCode)
        return Results.StatusCode(StatusCodes.Status502BadGateway);

    if (normalized.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
    {
        var playlist = await upstream.Content.ReadAsStringAsync(ct);
        if (playlist.Length > 512 * 1024)
            return Results.StatusCode(StatusCodes.Status502BadGateway);
        string Proxy(string reference)
        {
            if (!Uri.TryCreate(streamDirectory, reference, out var resolved) ||
                !resolved.AbsoluteUri.StartsWith(streamDirectory.AbsoluteUri, StringComparison.Ordinal)) return "";
            var relative = resolved.AbsolutePath[streamDirectory.AbsolutePath.Length..];
            if (!HlsStreamResourcePolicy.TryNormalize(relative, out var res)) return "";
            return "/api/v1/mobile/media/stream?token=" + Uri.EscapeDataString(token)
                + "&resource=" + Uri.EscapeDataString(res);
        }
        var output = new List<string>();
        foreach (var line in playlist.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
            if (line.StartsWith('#'))
            {
                output.Add(System.Text.RegularExpressions.Regex.Replace(line, "URI=\"(?<uri>[^\"]+)\"",
                    match => "URI=\"" + Proxy(match.Groups["uri"].Value) + "\""));
                continue;
            }
            output.Add(Proxy(line.Trim()));
        }
        return Results.Content(string.Join('\n', output), "application/vnd.apple.mpegurl");
    }

    var bytes = await upstream.Content.ReadAsByteArrayAsync(ct);
    if (bytes.Length is 0 or > 20 * 1024 * 1024)
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    var contentType = upstream.Content.Headers.ContentType?.MediaType;
    if (contentType is not ("video/mp2t" or "video/iso.segment" or "video/mp4" or
        "application/octet-stream" or "audio/aac" or "text/vtt"))
        contentType = "application/octet-stream";
    return Results.Bytes(bytes, contentType);
});

endpoints.MapGet("/api/v1/mobile/superadmin/plans", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var counts = await db.Subscriptions.AsNoTracking()
        .GroupBy(item => item.PlanId)
        .Select(group => new { PlanId = group.Key, Count = group.Count() })
        .ToDictionaryAsync(item => item.PlanId, item => item.Count, ct);
    var featureRows = await db.PlanFeatures.AsNoTracking()
        .Where(item => item.IsEnabled)
        .Select(item => new { item.PlanId, item.FeatureKey })
        .ToListAsync(ct);
    var plans = await db.SubscriptionPlans.AsNoTracking()
        .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
        .Select(item => new { item.PlanId, item.Code, item.Name, item.CurrencyCode,
            item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice,
            item.MaxBuildings, item.MaxUsers, item.IsActive })
        .ToListAsync(ct);
    return Results.Ok(plans.Select(item => new MobileSaasPlanDto(
        item.PlanId, item.Code, item.Name, item.CurrencyCode,
        item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice,
        item.MaxBuildings, item.MaxUsers, item.IsActive, counts.GetValueOrDefault(item.PlanId),
        featureRows.Where(feature => feature.PlanId == item.PlanId).Select(feature => feature.FeatureKey)
            .OrderBy(key => key, StringComparer.Ordinal).ToArray())).ToArray());
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/plans/features", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    return Results.Ok(PlanFeatureCatalog.All.Select(item =>
        new MobilePlanFeatureDto(item.Key, item.Name, item.Description, item.SupportsLimit)).ToArray());
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/plans", async (
    MobilePlanCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();

    var code = (request.Code ?? "").Trim().ToUpperInvariant();
    var name = (request.Name ?? "").Trim();
    var currency = (request.CurrencyCode ?? "").Trim().ToUpperInvariant();
    if (code.Length is < 2 or > 32 || !code.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '-' or '_'))
        return Results.BadRequest(new { error = "invalid_plan_code" });
    if (name.Length is < 2 or > 100) return Results.BadRequest(new { error = "invalid_plan_name" });
    if (currency.Length != 3 || !currency.All(char.IsAsciiLetter))
        return Results.BadRequest(new { error = "invalid_currency" });
    if (request.MonthlyPrice < 0 || request.QuarterlyPrice < 0 || request.SemiAnnualPrice < 0 || request.AnnualPrice < 0)
        return Results.BadRequest(new { error = "negative_price" });
    if (request.AnnualPrice > 0 && request.MonthlyPrice > 0 && request.AnnualPrice > request.MonthlyPrice * 12)
        return Results.BadRequest(new { error = "annual_price_too_high" });
    if (request.MaxBuildings is < 0 or > 100000 || request.MaxUsers is < 0 or > 1000000)
        return Results.BadRequest(new { error = "invalid_limits" });
    var features = request.Features ?? Array.Empty<MobilePlanFeatureSelection>();
    if (features.Any(item => PlanFeatureCatalog.All.All(definition => definition.Key != item.Key)))
        return Results.BadRequest(new { error = "unknown_feature" });

    await using var db = await factory.CreateDbContextAsync(ct);
    if (await db.SubscriptionPlans.AnyAsync(item => item.Code == code, ct))
        return Results.Conflict(new { error = "plan_code_exists" });
    var now = DateTime.UtcNow;
    var plan = new SubscriptionPlanEntity
    {
        PlanId = Guid.NewGuid(),
        Code = code,
        Name = name,
        CurrencyCode = currency,
        MonthlyPrice = request.MonthlyPrice,
        QuarterlyPrice = request.QuarterlyPrice,
        SemiAnnualPrice = request.SemiAnnualPrice,
        AnnualPrice = request.AnnualPrice,
        MaxBuildings = request.MaxBuildings,
        MaxUsers = request.MaxUsers,
        SortOrder = request.SortOrder,
        IsActive = true,
        CreatedAtUtc = now
    };
    db.SubscriptionPlans.Add(plan);
    db.PlanFeatures.AddRange(PlanFeatureCatalog.All.Select(definition =>
    {
        var submitted = features.FirstOrDefault(item => item.Key == definition.Key);
        return new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(),
            PlanId = plan.PlanId,
            FeatureKey = definition.Key,
            IsEnabled = submitted?.Enabled == true,
            LimitValue = definition.SupportsLimit ? submitted?.Limit : null
        };
    }));
    await db.SaveChangesAsync(ct);
    await audit.LogAsync("saas.plan.created", userId: user.FindFirstValue(ClaimTypes.NameIdentifier),
        userRole: "superadmin",
        metadata: new { plan.PlanId, plan.Code, plan.CurrencyCode, plan.MonthlyPrice, plan.AnnualPrice },
        severity: "info");
    return Results.Ok(new { planId = plan.PlanId, code = plan.Code });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/plans/{id:guid}/toggle", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var plan = await db.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == id, ct);
    if (plan is null) return Results.NotFound();
    plan.IsActive = !plan.IsActive;
    plan.UpdatedAtUtc = DateTime.UtcNow;
    await db.SaveChangesAsync(ct);
    await audit.LogAsync(plan.IsActive ? "saas.plan.activated" : "saas.plan.deactivated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { plan.PlanId, plan.Code, plan.IsActive }, severity: "info");
    return Results.Ok(new { planId = plan.PlanId, isActive = plan.IsActive });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/tenant-billing", async (
    ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    var summary = await billing.GetBillingSummaryAsync(tenantId, accountId, ct);
    if (summary is null) return Results.Forbid();
    return Results.Ok(MapTenantBilling(summary));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/tenant-billing/payments", async (
    HttpRequest request, ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    if (request.ContentLength is > 15 * 1024 * 1024)
        return Results.StatusCode(StatusCodes.Status413PayloadTooLarge);
    if (!request.HasFormContentType) return Results.BadRequest(new { error = "multipart_required" });
    var form = await request.ReadFormAsync(ct);
    var proof = form.Files.GetFile("proof");
    if (proof is null || proof.Length <= 0)
        return Results.BadRequest(new { error = "proof_required" });
    if (!Enum.TryParse<SubscriptionBillingCycle>(form["billingCycle"].ToString(), true, out var cycle))
        return Results.BadRequest(new { error = "invalid_billing_cycle" });
    if (!Enum.TryParse<ManualPaymentMethod>(form["method"].ToString(), true, out var method))
        return Results.BadRequest(new { error = "invalid_payment_method" });
    var reference = form["externalReference"].ToString();
    var result = await billing.SubmitPaymentAsync(tenantId, accountId, cycle, method, reference, proof, ct);
    if (!result.Success) return Results.BadRequest(new { error = result.Error ?? "payment_failed" });
    return Results.Ok(new { paymentId = result.PaymentId });
}).RequireAuthorization("MobileBearer").WithMetadata(
    new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(15 * 1024 * 1024),
    new Microsoft.AspNetCore.Mvc.RequestFormLimitsAttribute { MultipartBodyLengthLimit = 15 * 1024 * 1024 });

endpoints.MapPost("/api/v1/mobile/tenant-billing/start", async (
    MobileTenantSubscriptionStartRequest body, ClaimsPrincipal user, TenantBillingService billing,
    CancellationToken ct) =>
{
    if (!Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    if (!Enum.TryParse<SubscriptionBillingCycle>(body.BillingCycle, true, out var cycle))
        return Results.BadRequest(new { error = "invalid_billing_cycle" });
    var result = await billing.StartNewSubscriptionAsync(tenantId, accountId, body.PlanId, cycle, ct);
    if (!result.Success) return Results.BadRequest(new { error = result.Error ?? "start_failed" });
    return Results.Ok(new { started = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/tenant-billing/proofs/{id:guid}", async (
    Guid id, ClaimsPrincipal user, TenantBillingService billing, CancellationToken ct) =>
{
    var tenantId = Guid.TryParse(user.FindFirstValue("tenant_id"), out var parsedTenant) ? parsedTenant : (Guid?)null;
    var accountId = Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedAccount) ? parsedAccount : (Guid?)null;
    var isPlatformSuperAdmin = string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase);
    var proof = await billing.GetProofDownloadAsync(id, tenantId, accountId, isPlatformSuperAdmin, ct);
    if (proof is null) return Results.NotFound();
    var bytes = await File.ReadAllBytesAsync(proof.FilePath, ct);
    return Results.File(bytes, proof.ContentType, proof.DownloadName);
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/superadmin/buildings/{buildingId}", async (
    string buildingId, MobileSuperAdminBuildingUpdateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 100)
        return Results.BadRequest(new { error = "invalid_building_name" });
    try
    {
        await buildings.UpdateAsync(buildingId, request.Name.Trim(), request.BuildingNumber,
            request.AdminWhatsapp, request.LogoUrl);
        await audit.LogAsync("building.updated", buildingId, null,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { request.Name }, "info");
        return Results.Ok(new { buildingId, updated = true });
    }
    catch (InvalidOperationException ex) { return Results.BadRequest(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/superadmin/buildings/{buildingId}", async (
    string buildingId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await buildings.DeleteAsync(buildingId);
    await audit.LogAsync("building.deleted", buildingId, null,
        user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin", null, "warning");
    return Results.Ok(new { buildingId, deleted = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/tenants/{tenantId:guid}/extend", async (
    Guid tenantId, MobileTenantExtendRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantSubscriptionAdministrationService administration,
    HttpContext context, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    var result = await administration.ExtendAsync(actorId, new[] { tenantId }, request.Days,
        request.Reason, context.TraceIdentifier, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "tenant_extend_failed" });
    await audit.LogAsync("saas.tenant.extended", userId: user.FindFirstValue(ClaimTypes.NameIdentifier),
        userRole: "superadmin", metadata: new { tenantId, request.Days, request.Reason }, severity: "info");
    return Results.Ok(new { tenantId, extended = result.ExtendedCount });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/tenants/{tenantId:guid}/status", async (
    Guid tenantId, MobileTenantStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TenantPlatformStatusService statusService,
    HttpContext context, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId)) return Results.Forbid();
    if (!Enum.TryParse<TenantStatus>(request.Status, true, out var status) ||
        status is not (TenantStatus.Active or TenantStatus.Suspended))
        return Results.BadRequest(new { error = "invalid_tenant_status" });
    var result = await statusService.SetStatusAsync(actorId, tenantId, status, request.Reason, context.TraceIdentifier, ct);
    if (!result.Success) return Results.Conflict(new { error = result.Error ?? "tenant_status_failed" });
    await audit.LogAsync(status == TenantStatus.Suspended ? "saas.tenant.suspended" : "saas.tenant.reactivated",
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier), userRole: "superadmin",
        metadata: new { tenantId, status = status.ToString(), request.Reason },
        severity: status == TenantStatus.Suspended ? "warning" : "info");
    return Results.Ok(new { tenantId, status = result.Status?.ToString() });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/overview", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    await using var db = await factory.CreateDbContextAsync(ct);
    var overview = new MobileSuperAdminOverviewResponse(
        await db.Tenants.CountAsync(ct),
        await db.Tenants.CountAsync(x => x.Status == TenantStatus.Active, ct),
        await db.Tenants.CountAsync(x => x.IsDemo, ct),
        await db.Subscriptions.CountAsync(ct),
        await db.Subscriptions.CountAsync(x => x.Status == SubscriptionStatus.Active, ct),
        await db.Subscriptions.CountAsync(x => x.Status == SubscriptionStatus.Trial, ct));
    return Results.Ok(overview);
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/superadmin/subscriptions", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IDbContextFactory<AppDbContext> factory,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct))
        return Results.Forbid();

    await using var db = await factory.CreateDbContextAsync(ct);
    var rows = await (
        from subscription in db.Subscriptions.AsNoTracking()
        join tenant in db.Tenants.AsNoTracking() on subscription.TenantId equals tenant.TenantId
        join plan in db.SubscriptionPlans.AsNoTracking() on subscription.PlanId equals plan.PlanId
        orderby subscription.CreatedAtUtc descending, subscription.SubscriptionId
        select new
        {
            tenant.TenantId, tenant.Name, tenant.TenantKey, TenantStatus = tenant.Status, tenant.IsDemo,
            PlanName = plan.Name, SubscriptionStatus = subscription.Status, subscription.BillingCycle,
            subscription.PriceAmount, subscription.CurrencyCode, subscription.CurrentPeriodEndUtc
        }).Take(100).ToListAsync(ct);

    var items = rows.Select(row => new MobileSuperAdminSubscriptionDto(
        row.TenantId, row.Name, row.TenantKey, row.TenantStatus.ToString(), row.IsDemo,
        row.PlanName, row.SubscriptionStatus.ToString(), row.BillingCycle.ToString(),
        row.PriceAmount, row.CurrencyCode, row.CurrentPeriodEndUtc)).ToArray();
    return Results.Ok(new MobileSuperAdminSubscriptionsResponse(items));
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/notifications", async (
    ClaimsPrincipal user, int page, int pageSize, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        // Same authorization as the other resident endpoints: a validated apartment
        // context already scopes every read to the caller's own apartment.
        if (string.IsNullOrWhiteSpace(apartmentId) || !await access.IsCurrentContextValidAsync(user, ct))
            return Results.Forbid();
        var result = await notifications.GetPageForResidentAsync(buildingId, apartmentId, page, pageSize, ct);
        var unread = await notifications.GetUnreadCountForResidentAsync(buildingId, apartmentId, ct);
        return Results.Ok(ToNotificationPage(result, unread));
    }

    if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessAsync(user, "notification.dispatch", ct)) return Results.Forbid();
        var result = await notifications.GetPageForAdminAsync(buildingId, page, pageSize, ct);
        var unread = await notifications.GetUnreadCountForAdminAsync(buildingId, ct);
        return Results.Ok(ToNotificationPage(result, unread));
    }

    return Results.Forbid();
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/notifications/{id}/read", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var recipientType = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase) ? "resident" :
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ? "admin" : "";
    var authorized = recipientType == "resident"
        ? await access.IsCurrentContextValidAsync(user, ct)
        : recipientType == "admin" && await access.CanAccessAsync(user, "notification.dispatch", ct);
    if (!authorized)
        return Results.Forbid();
    var apartmentId = recipientType == "resident" ? user.FindFirstValue("apartment_id") : null;
    if (recipientType == "resident" && string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
    var marked = await notifications.MarkReadAsync(buildingId, id, recipientType, apartmentId, ct);
    return marked ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/notifications/read-all", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var recipientType = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase) ? "resident" :
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ? "admin" : "";
    var authorized = recipientType == "resident"
        ? await access.IsCurrentContextValidAsync(user, ct)
        : recipientType == "admin" && await access.CanAccessAsync(user, "notification.dispatch", ct);
    if (!authorized)
        return Results.Forbid();
    var apartmentId = recipientType == "resident" ? user.FindFirstValue("apartment_id") : null;
    if (recipientType == "resident" && string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
    var markedCount = await notifications.MarkAllReadAsync(buildingId, recipientType, apartmentId, ct);
    return Results.Ok(new { markedCount });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/announcements", async (
    ClaimsPrincipal user, int page, int pageSize, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    List<Notification> all;
    if (role == "resident")
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId) || !await access.HasFeatureAsync(user, "notifications", ct))
            return Results.Forbid();
        all = await notifications.GetForResidentAsync(buildingId, apartmentId, 500, ct);
    }
    else if (role == "admin")
    {
        if (!await access.CanAccessAsync(user, "notification.dispatch", ct) ||
            !await access.HasFeatureAsync(user, "notifications", ct)) return Results.Forbid();
        all = await notifications.GetForAdminAsync(buildingId, 500, ct);
    }
    else return Results.Forbid();

    var items = all.Where(item => string.Equals(item.Type, "announcement", StringComparison.OrdinalIgnoreCase))
        .OrderByDescending(item => item.Ts, StringComparer.Ordinal).ToList();
    var safePageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 50);
    var safePage = Math.Max(1, page);
    var totalPages = Math.Max(1, (int)Math.Ceiling(items.Count / (double)safePageSize));
    safePage = Math.Min(safePage, totalPages);
    var pageItems = items.Skip((safePage - 1) * safePageSize).Take(safePageSize)
        .Select(item => new MobileNotificationDto(item.Id,
            DateTimeOffset.TryParse(item.Ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var created)
                ? created : DateTimeOffset.MinValue,
            item.Type, item.Title, item.Body, item.Read,
            DateTimeOffset.TryParse(item.ReadAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var readAt)
                ? readAt : null)).ToArray();
    return Results.Ok(new MobileNotificationsPageResponse(pageItems, safePage, safePageSize,
        items.Count, totalPages, items.Count(item => !item.Read)));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/announcements", async (
    MobileAnnouncementCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.CanAccessAsync(user, "notification.dispatch", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 250 ||
        string.IsNullOrWhiteSpace(request.Body) || request.Body.Trim().Length > 4000)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["announcement"] = ["ط¹ظ†ظˆط§ظ† ط§ظ„ط¥ط¹ظ„ط§ظ† ظˆظ…ط­طھظˆط§ظ‡ ظ…ط·ظ„ظˆط¨ط§ظ† ظˆط¨ط­ط¯ظˆط¯ ط§ظ„ط·ظˆظ„ ط§ظ„ظ…ط³ظ…ظˆط­."] });
    try
    {
        var result = await notifications.CreateBuildingAnnouncementAsync(buildingId,
            request.Title, request.Body, ct);
        return Results.Ok(new MobileAnnouncementCreatedResponse(result.MessageId.ToString("N"),
            result.RecipientCount, DateTimeOffset.UtcNow));
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/maintenance", async (
    ClaimsPrincipal user, int page, int pageSize, MobileRequestAuthorizer access,
    TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.HasFeatureAsync(user, "maintenance", ct)) return Results.Forbid();
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
        var records = await maintenance.GetResidentRequestsAsync(buildingId, apartmentId, ct);
        var items = records.Select(ToMaintenanceDto).ToArray();
        return Results.Ok(new MobileMaintenancePageResponse(items, 1, Math.Max(1, items.Length), items.Length, 1));
    }

    if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessAsync(user, "maintenance.manage", ct) ||
            !await access.HasFeatureAsync(user, "maintenance", ct)) return Results.Forbid();
        var result = await maintenance.GetPageAsync(buildingId, page, pageSize, ct);
        return Results.Ok(ToMaintenancePage(result));
    }

    return Results.Forbid();
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/maintenance", async (
    MobileMaintenanceCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase) ||
        !Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "maintenance", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200 ||
        (request.Description?.Length ?? 0) > 4000 || (request.Category?.Length ?? 0) > 100)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["ط¨ظٹط§ظ†ط§طھ ط·ظ„ط¨ ط§ظ„طµظٹط§ظ†ط© ط؛ظٹط± طµط­ظٹط­ط©."] });
    var created = await maintenance.CreateResidentRequestAsync(
        buildingId, apartmentId, accountId, request.Title, request.Description, request.Category, ct);
    return created is null ? Results.NotFound() : Results.Ok(ToMaintenanceDto(created));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/maintenance/{id}/status", async (
    string id, MobileMaintenanceStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.CanAccessAsync(user, "maintenance.manage", ct) ||
        !await access.HasFeatureAsync(user, "maintenance", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Status) || request.Status.Length > 32 ||
        (request.Reason?.Length ?? 0) > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["ط¨ظٹط§ظ†ط§طھ ط§ظ„ط­ط§ظ„ط© ط؛ظٹط± طµط­ظٹط­ط©."] });
    try
    {
        var updated = await maintenance.UpdateStatusAsync(
            buildingId, id, request.Status, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "admin",
            request.Reason, ct);
        return updated is null ? Results.NotFound() : Results.Ok(ToMaintenanceDto(updated));
    }
    catch (ArgumentException)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["ط­ط§ظ„ط© ط§ظ„طµظٹط§ظ†ط© ط؛ظٹط± ظ…ط¯ط¹ظˆظ…ط©."] });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");
endpoints.MapDelete("/api/v1/mobile/maintenance/{id}", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "maintenance", ct) ||
        !await access.CanAccessAsync(user, "maintenance.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return Results.BadRequest();
    try
    {
        var deleted = await maintenance.DeleteAsync(buildingId, id, ct);
        return deleted ? Results.Ok(new { requestId = id, deleted = true }) : Results.NotFound();
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/maintenance/{id}/post-expense", async (
    string id, MobileMaintenancePostExpenseRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetMaintenanceService maintenance,
    TargetFinanceReadService finance, TargetExpenseRevenueWorkflowService workflow,
    TargetAccountIdentityResolver identities, TargetNotificationsService notifications,
    IAuditLogger audit, ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "maintenance", ct) ||
        !await access.CanAccessAsync(user, "maintenance.manage", ct) ||
        !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.post", ct))
        return Results.Forbid();
    if (request.Amount <= 0m ||
        decimal.Round(request.Amount, 2, MidpointRounding.AwayFromZero) != request.Amount)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["amount"] = ["يجب إدخال تكلفة موجبة بدقة منزلتين عشريتين."] });

    var record = await maintenance.GetAsync(buildingId, id, ct);
    if (record is null) return Results.NotFound();
    if (record.AddedToExpense || string.Equals(record.Status, "cancelled", StringComparison.OrdinalIgnoreCase))
        return Results.Conflict(new { error = "maintenance_already_posted_or_cancelled" });

    var commandText = id.StartsWith("mnt-", StringComparison.OrdinalIgnoreCase) ? id[4..] : id;
    if (!Guid.TryParse(commandText, out var commandId) || commandId == Guid.Empty)
        return Results.BadRequest(new { error = "invalid_maintenance_id" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();

    var monthKey = record.Date.Length >= 7 ? record.Date[..7] : "";
    if (monthKey.Length != 7 || !DateOnly.TryParseExact(monthKey + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.Conflict(new { error = "invalid_maintenance_date" });

    try
    {
        var month = await finance.GetMonthAsync(buildingId, monthKey, "expense", ct);
        var category = month.Categories.FirstOrDefault(item => item.Active &&
                (item.Name.Contains("صيانة", StringComparison.OrdinalIgnoreCase) ||
                 item.Name.Contains("maintenance", StringComparison.OrdinalIgnoreCase)))
            ?? month.Categories.FirstOrDefault(item => item.Active && item.Id == "other")
            ?? month.Categories.FirstOrDefault(item => item.Active);
        if (category is null) return Results.Conflict(new { error = "no_active_expense_category" });

        var note = "صيانة: " + record.Title +
            (string.IsNullOrWhiteSpace(record.Vendor) ? "" : $" — {record.Vendor}");
        var ledgerId = await workflow.AddExpenseAsync(buildingId, monthKey, category.Id,
            note, request.Amount, record.Date, commandId, actorId.Value, ct);

        if (!await maintenance.MarkAddedToExpenseAsync(buildingId, id, ct))
            return Results.Conflict(new { error = "expense_posted_but_maintenance_link_missing", ledgerId });

        await audit.LogAsync("maintenance.posted_to_expenses", buildingId: buildingId,
            userId: user.Identity?.Name ?? "admin", userRole: "admin",
            metadata: new { record.Id, amount = request.Amount, monthKey, categoryId = category.Id });

        var logger = loggerFactory.CreateLogger("MobileMaintenanceExpense");
        var apartmentIds = await maintenance.GetActiveApartmentIdsAsync(buildingId, ct);
        var buildingName = await maintenance.GetBuildingNameAsync(buildingId, ct) ?? "";
        foreach (var apartmentId in apartmentIds)
        {
            try
            {
                await notifications.CreateResidentDepositNoticeAsync(buildingId, apartmentId,
                    "مصروف صيانة جديد", $"{category.Name}: {request.Amount:0.##} — {buildingName}",
                    ct, "expense_new", "\U0001F4B8");
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Maintenance expense notification failed for building {BuildingId}, apartment {ApartmentId}.",
                    buildingId, apartmentId);
            }
        }

        return Results.Ok(new MobileFinanceRecordMutationResponse(
            ledgerId.ToString("D"), "expense", "posted", monthKey));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/wallet", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet,
    CancellationToken ct, string? fromMonth = null, string? toMonth = null,
    string? type = null, string? status = null, int page = 1, int pageSize = 20) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
        if (!ValidWalletMonth(fromMonth) || !ValidWalletMonth(toMonth) ||
            (fromMonth is not null && toMonth is not null && string.CompareOrdinal(fromMonth, toMonth) > 0))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["الفترة يجب أن تكون بصيغة YYYY-MM وبترتيب صحيح."] });
        var allowedTypes = new[] { "deposit", "expense", "revenue", "adjustment", "carry_over", "monthly_fee_due" };
        var allowedStatuses = new[] { "confirmed", "pending", "cancelled", "reversed" };
        type = string.IsNullOrWhiteSpace(type) ? null : type.Trim().ToLowerInvariant();
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
        if ((type is not null && !allowedTypes.Contains(type, StringComparer.Ordinal)) ||
            (status is not null && !allowedStatuses.Contains(status, StringComparer.Ordinal)))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["filter"] = ["نوع الحركة أو الحالة غير مدعوم."] });
        page = Math.Clamp(page <= 0 ? 1 : page, 1, 10000);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);
        var snapshot = await wallet.GetApartmentAsync(buildingId, apartmentId, fromMonth, toMonth, cancellationToken: ct);
        var filtered = snapshot.Transactions.AsEnumerable();
        if (type is not null) filtered = filtered.Where(x => string.Equals(x.Type, type, StringComparison.OrdinalIgnoreCase));
        if (status is not null) filtered = filtered.Where(x => string.Equals(x.Status, status, StringComparison.OrdinalIgnoreCase));
        var total = filtered.Count();
        var transactions = filtered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new MobileWalletTransactionDto(x.Id, x.Type, x.Status, x.Amount, x.Note, x.CreatedAt)).ToArray();
        return Results.Ok(new MobileResidentWalletResponse(snapshot.Balance, transactions,
            snapshot.PendingDeposits.Select(x => new MobileWalletPendingDepositDto(
                x.Id, x.Number, x.Amount, x.Note, x.Status, x.CreatedAt)).ToArray(),
            page, pageSize, total, page * pageSize < total));
    }

    if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessAsync(user, "wallet.read", ct)) return Results.Forbid();
        var months = await wallet.GetFinancialPeriodKeysAsync(buildingId, ct);
        var month = months.LastOrDefault() ?? DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var snapshot = await wallet.GetAdminSnapshotAsync(buildingId, month, ct);
        var totals = snapshot.Totals;
        return Results.Ok(new MobileAdminWalletResponse(month, totals.TotalWallet,
            totals.Collected, totals.Expenses, totals.Revenues, totals.OpenCount,
            totals.ClosedCount, snapshot.Balances.Count));
    }

    return Results.Forbid();
}).RequireAuthorization("MobileBearer");

static bool ValidWalletMonth(string? month) => month is null ||
    (month.Length == 7 && DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _));

endpoints.MapPost("/api/v1/mobile/invoices/issue", async (
    MobileInvoiceIssueRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    InvoiceService invoices, CancellationToken ct) =>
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["ط§ظ„ظپطھط±ط© ط§ظ„ظ…ط§ظ„ظٹط© ظٹط¬ط¨ ط£ظ† طھظƒظˆظ† ط¨طµظٹط؛ط© yyyy-MM."] });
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
        return Results.NotFound(new { error = "ط§ظ„ظپطھط±ط© ط§ظ„ظ…ط§ظ„ظٹط© ط؛ظٹط± ظ…طھط§ط­ط©." });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/invoices/{month}/pdf", async (
    string month, ClaimsPrincipal user, HttpRequest request, HttpResponse response, MobileRequestAuthorizer access,
    InvoiceService invoices, InvoicePdfService pdf, QrSecurityService qrSecurity,
    IAuditLogger audit, CancellationToken ct) =>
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
            catch (CultureNotFoundException) { }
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
    TargetWalletReadService wallet, TargetDepositWorkflowService deposits,
    TargetAccountIdentityResolver identities, CancellationToken ct) =>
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["deposit"] = ["ط¨ظٹط§ظ†ط§طھ ط§ظ„ط¥ظٹط¯ط§ط¹ ط؛ظٹط± طµط­ظٹط­ط©."] });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var month = string.IsNullOrWhiteSpace(request.Month)
        ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct)
        : request.Month;
    if (month.Length != 7 || !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
        CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["ط§ظ„ظپطھط±ط© ط§ظ„ظ…ط§ظ„ظٹط© ط؛ظٹط± طµط­ظٹط­ط©."] });
    var submission = await wallet.GetSubmissionContextAsync(buildingId, month, ct);
    if (submission is null) return Results.Conflict(new { error = "ط§ظ„ظپطھط±ط© ط§ظ„ظ…ط§ظ„ظٹط© ظ…ط؛ظ„ظ‚ط© ط£ظˆ ط؛ظٹط± ظ…طھط§ط­ط©." });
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
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet, CancellationToken ct) =>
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
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet,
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
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    CloudinaryService cloudinary, CancellationToken ct) =>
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
    WalletReceiptAccessService receipts, CancellationToken ct) =>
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

endpoints.MapGet("/api/v1/mobile/polls", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct))
        return Results.Forbid();
    var resident = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase);
    if (!resident && !string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    if (!resident && !await access.CanAccessAsync(user, "polls.manage", ct)) return Results.Forbid();
    var apartmentId = resident ? user.FindFirstValue("apartment_id") : null;
    if (resident && (string.IsNullOrWhiteSpace(apartmentId) ||
        !await polls.IsActiveApartmentAsync(buildingId, apartmentId, ct))) return Results.Forbid();
    var page = await polls.GetPageAsync(buildingId, 1, 100, activeOnly: resident,
        cancellationToken: ct, subjectReference: apartmentId);
    return Results.Ok(new MobilePollsResponse(page.Items.Select(p => new MobilePollDto(
        p.Id, p.Question, p.Description, p.Options.Select(o => new MobilePollOptionDto(o.Id, o.Text, o.VoteCount)).ToArray(),
        p.CreatedAt, p.Deadline, p.Closed, p.TotalVotes, p.HasVoted)).ToArray(),
        page.TotalItems, page.CurrentPage, page.PageSize));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/polls/{id}/vote", async (
    string id, MobilePollVoteRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "polls", ct) ||
        !await polls.IsActiveApartmentAsync(buildingId, apartmentId, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.OptionId) || request.OptionId.Length > 64)
        return Results.BadRequest();
    var voted = await polls.VoteAsync(buildingId, id, apartmentId, request.OptionId, ct);
    return voted ? Results.Ok(new { pollId = id, hasVoted = true }) :
        Results.Conflict(new { error = "The poll is closed, unavailable, or this apartment has already voted." });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/polls", async (
    MobilePollCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct)) return Results.Forbid();
    if (request.Options is null || request.Options.Count is < 2 or > 20)
        return Results.BadRequest(new { error = "A poll requires between 2 and 20 options." });
    try
    {
        var created = await polls.CreateAsync(buildingId, request.Question, request.Description,
            request.Options, request.Deadline, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin", ct);
        return Results.Ok(new MobilePollDto(created.Id, created.Question, created.Description,
            created.Options.Select(o => new MobilePollOptionDto(o.Id, o.Text, o.VoteCount)).ToArray(),
            created.CreatedAt, created.Deadline, created.Closed, created.TotalVotes, created.HasVoted));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["poll"] = [ex.Message] }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/polls/{id}/status", async (
    string id, MobilePollStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return Results.BadRequest();
    var updated = await polls.SetClosedAsync(buildingId, id, request.Closed, ct);
    return updated ? Results.Ok(new { pollId = id, closed = request.Closed }) : Results.NotFound();
}).RequireAuthorization("MobileBearer");
endpoints.MapDelete("/api/v1/mobile/polls/{id}", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return Results.BadRequest();
    if (await polls.GetAsync(buildingId, id, ct) is null) return Results.NotFound();
    var deleted = await polls.DeleteAsync(buildingId, id, ct);
    return deleted
        ? Results.Ok(new { pollId = id, deleted = true })
        : Results.Conflict(new { error = "A poll cannot be deleted after voting or lifecycle activity." });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/cancel", async (
    Guid id, MobileDepositCancelRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.cancel", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        return Results.BadRequest(new { error = "A cancellation reason of 1 to 500 characters is required." });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var cancelled = await deposits.CancelAsync(id, actorId.Value, request.Reason, ct);
        return cancelled ? Results.Ok(new { depositId = id, status = "cancelled" }) : Results.NotFound();
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/reverse", async (
    Guid id, MobileDepositReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.reverse", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        return Results.BadRequest(new { error = "A reversal reason of 1 to 500 characters is required." });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await deposits.ReverseConfirmedAsync(id, actorId.Value, request.Reason, ct);
        return reversalId is null ? Results.NotFound() :
            Results.Ok(new MobileDepositReverseResponse(id.ToString("D"), reversalId.Value.ToString("D"), "reversed"));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/confirm", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.confirm", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var ledgerId = await deposits.ConfirmAsync(id, actorId.Value,
            user.FindFirstValue(ClaimTypes.NameIdentifier), ct);
        return ledgerId is null ? Results.NotFound() :
            Results.Ok(new MobileDepositConfirmResponse(id.ToString("D"), ledgerId.Value.ToString("D"), "confirmed"));
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/finance/expenses", async (
    string? month, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetWalletReadService wallet, TargetFinanceReadService finance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.read", ct)) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : month.Trim();
    if (monthKey.Length != 7 || !DateOnly.TryParseExact(monthKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return Results.BadRequest(new { error = "invalid_month" });
    var snapshot = await finance.GetMonthAsync(buildingId, monthKey, "expense", ct);
    return Results.Ok(new { month = monthKey, items = snapshot.Expenses, categories = snapshot.Categories, total = snapshot.Total });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/expenses", async (
    MobileFinanceRecordCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.post", ct)) return Results.Forbid();
    if (!Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_command_id" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(request.Month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : request.Month.Trim();
    try
    {
        var id = await workflow.AddExpenseAsync(buildingId, monthKey, request.CategoryId, request.Note,
            request.Amount, request.Date, commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(id.ToString("D"), "expense", "posted", monthKey));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/expenses/{id}/reverse", async (
    string id, MobileFinanceRecordReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.reverse", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500 ||
        !Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_reversal_request" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await workflow.ReverseAsync(false, buildingId, id, request.Reason.Trim(), commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(reversalId.ToString("D"), "expense", "reversed", ""));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/finance/revenues", async (
    string? month, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetWalletReadService wallet, TargetFinanceReadService finance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.read", ct)) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : month.Trim();
    if (monthKey.Length != 7 || !DateOnly.TryParseExact(monthKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return Results.BadRequest(new { error = "invalid_month" });
    var snapshot = await finance.GetMonthAsync(buildingId, monthKey, "revenue", ct);
    return Results.Ok(new { month = monthKey, items = snapshot.Revenues, categories = snapshot.Categories, total = snapshot.Total });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/revenues", async (
    MobileFinanceRecordCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.post", ct)) return Results.Forbid();
    if (!Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_command_id" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(request.Month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : request.Month.Trim();
    try
    {
        var id = await workflow.AddRevenueAsync(buildingId, monthKey, request.CategoryId, request.Note,
            request.Amount, request.Date, commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(id.ToString("D"), "revenue", "posted", monthKey));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/revenues/{id}/reverse", async (
    string id, MobileFinanceRecordReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.reverse", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500 ||
        !Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_reversal_request" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await workflow.ReverseAsync(true, buildingId, id, request.Reason.Trim(), commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(reversalId.ToString("D"), "revenue", "reversed", ""));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/finance/categories", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    return Results.Ok(new
    {
        buildingId,
        expenses = categories.GetExpenseCategories(building).Select(c => new
            { id = c.Id, name = c.Name, color = c.Color, active = c.Active, order = c.Order }),
        revenues = categories.GetRevenueCategories(building).Select(c => new
            { id = c.Id, name = c.Name, color = c.Color, active = c.Active, order = c.Order })
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/categories", async (
    MobileFinanceCategoryRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100 ||
        (request.Color?.Trim().Length ?? 0) > 20) return Results.BadRequest(new { error = "invalid_category" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var created = await categories.AddAsync(building, request.IsExpense, request.Name.Trim(),
        request.Color ?? "#888888", actorId);
    return Results.Created($"/api/v1/mobile/finance/categories/{(request.IsExpense ? "expense" : "revenue")}/{created.Id}",
        new { id = created.Id, name = created.Name, color = created.Color, active = created.Active, order = created.Order });
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/finance/categories/{id}", async (
    string id, MobileFinanceCategoryRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 120 ||
        string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100 ||
        (request.Color?.Trim().Length ?? 0) > 20) return Results.BadRequest(new { error = "invalid_category" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var updated = await categories.UpdateAsync(building, request.IsExpense, id, request.Name.Trim(),
        request.Color ?? "#888888", request.Active, actorId);
    return updated ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/finance/categories/{id}", async (
    string id, bool isExpense, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 120) return Results.BadRequest();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var deletedOrDeactivated = await categories.DeleteAsync(building, isExpense, id, actorId);
    return deletedOrDeactivated ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/finance/categories/order", async (
    MobileFinanceCategoryOrderRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (request.Ids is null || request.Ids.Count > 200 ||
        request.Ids.Any(string.IsNullOrWhiteSpace) ||
        request.Ids.Distinct(StringComparer.Ordinal).Count() != request.Ids.Count)
        return Results.BadRequest(new { error = "invalid_category_order" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var available = request.IsExpense ? categories.GetExpenseCategories(building) : categories.GetRevenueCategories(building);
    if (request.Ids.Any(id => available.All(c => !string.Equals(c.Id, id, StringComparison.Ordinal))))
        return Results.BadRequest(new { error = "category_not_in_building" });
    await categories.ReorderAsync(building, request.IsExpense, request.Ids, actorId);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer");


endpoints.MapGet("/api/v1/mobile/reports/financial", async (
    string? range, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ReportsService reports, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "reports", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ViewReports, ct))
        return Results.Forbid();
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "6m" : range.Trim().ToLowerInvariant();
    if (selectedRange is not ("6m" or "12m" or "year" or "all"))
        return Results.BadRequest(new { error = "invalid_report_range" });
    var currentMonth = await reports.GetCurrentPeriodKeyAsync(buildingId, ct);
    var report = await reports.BuildReportAsync(buildingId, selectedRange, currentMonth, ct);
    return Results.Ok(new
    {
        building = new { id = report.Building.Id, name = report.Building.Name, number = report.Building.BuildingNumber },
        range = report.Range,
        summary = new
        {
            collected = report.TotalCollected, revenues = report.TotalRevenues,
            expenses = report.TotalExpenses, netBalance = report.NetBalance,
            monthlyAverage = report.AvgMonthly
        },
        monthly = report.Monthly.Select(item => new
        {
            month = item.Month, label = item.Label, collected = item.Collected,
            revenues = item.Revenues, expenses = item.Expenses,
            net = item.Collected + item.Revenues - item.Expenses
        }),
        expenseCategories = report.Categories.Select(item => new
            { name = item.Name, color = item.Color, total = item.Total }),
        wallets = report.Wallet.Select(item => new
            { apartmentId = item.ApartmentId, apartmentNumber = item.Number, owner = item.Owner, balance = item.Balance }),
        debtors = report.Debtors.Select(item => new
            { apartmentNumber = item.Apt.Number, owner = item.Apt.Owner, balance = item.Balance }),
        creditors = report.Creditors.Select(item => new { apartmentNumber = item.Apt.Number, owner = item.Apt.Owner, balance = item.Balance })
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/reports/financial/export.csv", async (
    string? range, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ReportsService reports, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "reports", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ViewReports, ct))
        return Results.Forbid();
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "6m" : range.Trim().ToLowerInvariant();
    if (selectedRange is not ("6m" or "12m" or "year" or "all"))
        return Results.BadRequest(new { error = "invalid_report_range" });
    var currentMonth = await reports.GetCurrentPeriodKeyAsync(buildingId, ct);
    var report = await reports.BuildReportAsync(buildingId, selectedRange, currentMonth, ct);
    static string Csv(string? value)
    {
        var safe = value ?? "";
        if (safe.StartsWith('=') || safe.StartsWith('+') || safe.StartsWith('-') || safe.StartsWith('@') ||
            safe.StartsWith('\t') || safe.StartsWith('\r'))
            safe = "'" + safe;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
    var builder = new StringBuilder();
    builder.Append('\uFEFF');
    void Row(params string[] cells) => builder.AppendLine(string.Join(",", cells.Select(Csv)));
    Row(report.Building.Name, report.Building.BuildingNumber);
    Row("Range", selectedRange);
    Row("Collected", report.TotalCollected.ToString(CultureInfo.InvariantCulture));
    Row("Revenues", report.TotalRevenues.ToString(CultureInfo.InvariantCulture));
    Row("Expenses", report.TotalExpenses.ToString(CultureInfo.InvariantCulture));
    Row("Net balance", report.NetBalance.ToString(CultureInfo.InvariantCulture));
    Row("Month", "Collected", "Revenues", "Expenses", "Net");
    foreach (var item in report.Monthly)
        Row(item.Month, item.Collected.ToString(CultureInfo.InvariantCulture),
            item.Revenues.ToString(CultureInfo.InvariantCulture), item.Expenses.ToString(CultureInfo.InvariantCulture),
            (item.Collected + item.Revenues - item.Expenses).ToString(CultureInfo.InvariantCulture));
    await audit.LogAsync("report_export", buildingId,
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin",
        userRole: "admin", metadata: new { format = "CSV", range = selectedRange });
    var bytes = Encoding.UTF8.GetBytes(builder.ToString());
    return Results.File(bytes, "text/csv; charset=utf-8",
        $"report-{report.Building.BuildingNumber}-{DateTime.UtcNow:yyyy-MM-dd}.csv");
}).RequireAuthorization("MobileBearer");


endpoints.MapGet("/api/v1/mobile/platform/languages", async (
    string? culture, string? category, string? search, bool missingOnly,
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    await languages.RefreshRuntimeAsync(ct);
    var page = await languages.GetPageAsync(culture, category, search, missingOnly, ct);
    return Results.Ok(new
    {
        page.Culture, page.Category, page.Search, page.MissingOnly, page.TotalKeys, page.MissingCount,
        languages = page.Languages,
        groups = page.Groups,
        translations = page.Entries
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/languages", async (
    MobileLanguageSaveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Culture) || request.Culture.Length > 16 ||
        string.IsNullOrWhiteSpace(request.EnglishName) || request.EnglishName.Length > 80 ||
        string.IsNullOrWhiteSpace(request.NativeName) || request.NativeName.Length > 80 ||
        (request.FallbackCulture?.Length ?? 0) > 16 || (request.Flag?.Length ?? 0) > 32 ||
        request.SortOrder is < 0 or > 10000)
        return Results.BadRequest(new { error = "invalid_language" });
    var result = await languages.SaveLanguageAsync(request.Culture, request.EnglishName,
        request.NativeName, request.Direction, request.FallbackCulture, request.Flag,
        request.Enabled, request.IsDefault, request.SortOrder, actor, ct);
    return result.Success ? Results.Ok(new { result.Message }) : Results.BadRequest(new { result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations", async (
    MobileTranslationSaveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Key) || request.Key.Length > 200 ||
        string.IsNullOrWhiteSpace(request.Culture) || request.Culture.Length > 16 ||
        (request.Category?.Length ?? 0) > 100 || (request.SourceGroup?.Length ?? 0) > 160 ||
        (request.Description?.Length ?? 0) > 500 || request.Value is null || request.Value.Length > 4000)
        return Results.BadRequest(new { error = "invalid_translation" });
    var result = await languages.SaveTranslationAsync(request.Key, request.Category ?? "Shared",
        request.SourceGroup ?? "Shared", request.Description, request.Culture, request.Value, actor, ct);
    return result.Success ? Results.Ok(new { result.Message }) : Results.BadRequest(new { result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/platform/translations/template.xlsx", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var bytes = await languages.ExportExcelAsync(ct);
    return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        "translations-template.xlsx");
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations/import/preview.xlsx", async (
    [FromForm] IFormFile file, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    if (file is null || file.Length is 0 or > 5 * 1024 * 1024)
        return Results.BadRequest(new { error = "invalid_excel_file" });
    try
    {
        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
        var hash = Convert.ToHexString(SHA256.HashData(bytes));
        var preview = await languages.PreviewExcelImportAsync(rows, hash, ct);
        return Results.Ok(new { preview.TotalRows, preview.CreateCount, preview.UpdateCount,
            preview.UnchangedCount, preview.SkippedCount, preview.InvalidCount, preview.Sha256, preview.Items });
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.BadRequest(new { error = "invalid_translation_workbook", detail = ex.Message });
    }
}).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/platform/translations/import/confirm.xlsx", async (
    [FromForm] IFormFile file, [FromForm] string expectedSha256, ClaimsPrincipal user,
    MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (file is null || file.Length is 0 or > 5 * 1024 * 1024 ||
        string.IsNullOrWhiteSpace(expectedSha256) || expectedSha256.Length != 64)
        return Results.BadRequest(new { error = "invalid_excel_confirmation" });
    try
    {
        await using var input = file.OpenReadStream();
        using var buffer = new MemoryStream();
        await input.CopyToAsync(buffer, ct);
        var bytes = buffer.ToArray();
        var actualHash = Convert.ToHexString(SHA256.HashData(bytes));
        if (!CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(actualHash),
            Encoding.ASCII.GetBytes(expectedSha256.Trim().ToUpperInvariant())))
            return Results.Conflict(new { error = "workbook_changed_after_preview" });
        var rows = LanguageAdministrationService.ParseTranslationExcel(bytes);
        var preview = await languages.PreviewExcelImportAsync(rows, actualHash, ct);
        if (preview.InvalidCount > 0)
            return Results.BadRequest(new { error = "workbook_contains_invalid_rows", preview.InvalidCount, preview.Items });
        var imported = await languages.ImportTranslationsAsync(rows, actor, ct);
        return Results.Ok(new { imported, preview.CreateCount, preview.UpdateCount, preview.UnchangedCount, preview.SkippedCount });
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
        return Results.BadRequest(new { error = "invalid_translation_workbook", detail = ex.Message });
    }
}).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

endpoints.MapGet("/api/v1/mobile/platform/translations/export.csv", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var csv = await languages.ExportCsvAsync(ct);
    var bytes = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(csv)).ToArray();
    return Results.File(bytes, "text/csv; charset=utf-8", "translations.csv");
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/translations/import", async (
    MobileTranslationImportRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    LanguageAdministrationService languages, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (request.Rows is null || request.Rows.Count is 0 or > 2000 ||
        request.Rows.Any(row => row.Key?.Length > 200 || row.Culture?.Length > 16 ||
            row.Category?.Length > 100 || row.SourceGroup?.Length > 160 ||
            row.Description?.Length > 500 || row.Value?.Length > 4000))
        return Results.BadRequest(new { error = "invalid_translation_import" });
    var imported = await languages.ImportTranslationsAsync(request.Rows, actor, ct);
    return Results.Ok(new { imported });
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/platform/translations/scan", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, LanguageAdministrationService languages,
    IWebHostEnvironment environment, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageSettingsGlobal, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    var discovered = await languages.ScanSourceFilesAsync(environment.ContentRootPath, actor, ct);
    return Results.Ok(new { discovered });
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");


endpoints.MapGet("/api/v1/mobile/platform/permissions", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var catalog = AdminPermissions.All.Select(key => new
    {
        key,
        label = AdminPermissions.LabelAr(key),
        description = AdminPermissions.DescriptionAr(key),
        category = AdminPermissions.CategoryOf(key).ToString()
    }).ToArray();
    var templates = new[]
    {
        new { key = "full", permissions = AdminPermissions.TemplateAdminFull.ToArray() },
        new { key = "super", permissions = AdminPermissions.TemplateAdminSuper.ToArray() },
        new { key = "financial", permissions = AdminPermissions.TemplateAdminFinancial.ToArray() },
        new { key = "maintenance", permissions = AdminPermissions.TemplateAdminMaintenance.ToArray() }
    };
    return Results.Ok(new { permissions = catalog, templates });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/platform/permissions/{adminId}", async (
    string adminId, ClaimsPrincipal user, MobileRequestAuthorizer access, AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    if (!Guid.TryParse(adminId, out _)) return Results.BadRequest(new { error = "invalid_admin_id" });
    var admin = await admins.GetAdminAsync(adminId);
    if (admin is null) return Results.NotFound();
    return Results.Ok(new { adminId, admin.Name, admin.BuildingIds, permissions = admin.Permissions ?? [] });
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/platform/permissions/{adminId}", async (
    string adminId, MobilePermissionUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (!Guid.TryParse(adminId, out _) || request.Permissions is null ||
        request.Permissions.Count > AdminPermissions.All.Count ||
        request.Permissions.Any(permission => !AdminPermissions.All.Contains(permission, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "invalid_permissions" });
    var admin = await admins.GetAdminAsync(adminId);
    if (admin is null) return Results.NotFound();
    await admins.SyncPermissionsAsync(adminId, request.Permissions.Distinct(StringComparer.Ordinal).ToList(), actor);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/platform/permissions/{adminId}/templates/{template}", async (
    string adminId, string template, ClaimsPrincipal user, MobileRequestAuthorizer access,
    AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
    if (!Guid.TryParse(adminId, out _)) return Results.BadRequest(new { error = "invalid_admin_id" });
    var permissions = template.ToLowerInvariant() switch
    {
        "full" => AdminPermissions.TemplateAdminFull,
        "super" => AdminPermissions.TemplateAdminSuper,
        "financial" => AdminPermissions.TemplateAdminFinancial,
        "maintenance" => AdminPermissions.TemplateAdminMaintenance,
        _ => null
    };
    if (permissions is null) return Results.BadRequest(new { error = "invalid_permission_template" });
    var admin = await admins.GetAdminAsync(adminId);
    if (admin is null) return Results.NotFound();
    await admins.SyncPermissionsAsync(adminId, permissions.ToList(), actor);
    return Results.Ok(new { template, permissions });
}).RequireAuthorization("MobileBearer");



        endpoints.MapPost("/api/v1/mobile/resident/phone-correction", async (
            MobilePhoneCorrectionSubmitRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] IDbContextFactory<AppDbContext> factory,
            [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.IsCurrentContextValidAsync(user, ct))
                return Results.Forbid();
            var accountText = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var buildingId = user.FindFirstValue("building_id");
            var apartmentId = user.FindFirstValue("apartment_id");
            if (!Guid.TryParse(accountText, out var accountId) ||
                string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
                return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.RequestedPhone) || request.RequestedPhone.Length > 32)
                return Results.BadRequest(new { error = "invalid_requested_phone" });

            await using var db = await factory.CreateDbContextAsync(ct);
            var account = await db.UserAccounts.AsNoTracking()
                .SingleOrDefaultAsync(item => item.AccountId == accountId, ct);
            if (account is null) return Results.NotFound();
            var person = await db.Persons.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PersonId == account.PersonId && !item.IsArchived, ct);
            if (person is null || string.IsNullOrWhiteSpace(person.PrimaryPhone))
                return Results.Conflict(new { error = "registered_phone_unavailable" });

            var submitted = await corrections.SubmitAsync(person.PersonId, person.PrimaryPhone, request.RequestedPhone,
                buildingId, apartmentId);
            return submitted ? Results.Accepted(value: new { submitted = true, reviewRequired = true })
                : Results.Conflict(new { error = "phone_correction_request_rejected" });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

        endpoints.MapGet("/api/v1/mobile/admin/phone-corrections", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role);
            if (user.HasClaim("impersonated", "true")) return Results.Forbid();
            if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
                return Results.Ok(await corrections.GetPendingAsync(null, true));
            }
            if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
                !await access.IsCurrentContextValidAsync(user, ct) ||
                !await access.HasFeatureAsync(user, "resident_management", ct) ||
                !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct))
                return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            return Results.Ok(await corrections.GetPendingAsync(buildingId, false));
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/admin/phone-corrections/{requestId:guid}/review", async (
            Guid requestId, MobilePhoneCorrectionReviewRequest request, ClaimsPrincipal user,
            MobileRequestAuthorizer access, [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role);
            if (user.HasClaim("impersonated", "true")) return Results.Forbid();
            var superAdmin = string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase);
            string? buildingId = null;
            if (superAdmin)
            {
                if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
            }
            else
            {
                if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
                    !await access.IsCurrentContextValidAsync(user, ct) ||
                    !await access.HasFeatureAsync(user, "resident_management", ct) ||
                    !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
                buildingId = user.FindFirstValue("building_id");
                if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            }
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
                return Results.BadRequest(new { error = "review_reason_required" });
            var reviewed = await corrections.ReviewAsync(requestId, actor, request.Approve,
                request.Reason, superAdmin, buildingId);
            return reviewed ? Results.Ok(new { reviewed = true })
                : Results.Conflict(new { error = "phone_correction_review_rejected" });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

        // Backup administration is a platform-level operation, matching the MVC BackupController.
        endpoints.MapGet("/api/v1/mobile/platform/backups", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] BackupService backup,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.ViewBackups, ct))
                return Results.Forbid();

            var stats = await backup.GetStatsAsync();
            var files = scheduled.ListBackupFiles(env).Select(item => new
            {
                fileName = item.FileName, fileSize = item.FileSize, createdAtUtc = item.CreatedAt
            }).ToArray();
            var history = await scheduled.GetHistoryAsync(env, 100);
            var settings = await scheduled.GetSettingsAsync();
            var collections = BackupService.GetKnownCollections().Select(item => new
            {
                name = item.Key, label = item.Value
            }).ToArray();
            return Results.Ok(new { collections, stats, files, history, schedule = settings });
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/create", async (
            MobileBackupCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (request.Collections is null || request.Collections.Count == 0 ||
                request.Collections.Count > BackupService.GetKnownCollections().Count ||
                request.Collections.Distinct(StringComparer.Ordinal).Count() != request.Collections.Count ||
                request.Collections.Any(name => !BackupService.GetKnownCollections().ContainsKey(name)))
                return Results.BadRequest(new { error = "invalid_backup_collections" });

            var (bytes, result) = await backup.CreateBackupAsync(request.Collections, actor);
            if (!result.Success) return Results.Problem(
                title: "Backup creation failed", detail: "The backup was incomplete; no file was returned.",
                statusCode: StatusCodes.Status500InternalServerError);
            return Results.File(bytes, "application/zip", result.FileName ?? "building-management-backup.zip");
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/restore/preview", async (
            IFormFile backupFile, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.RestoreBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (backupFile is null || backupFile.Length is <= 0 or > 100L * 1024 * 1024 ||
                !string.Equals(Path.GetExtension(backupFile.FileName), ".zip", StringComparison.OrdinalIgnoreCase))
                return Results.BadRequest(new { error = "invalid_backup_file" });

            await using var stream = backupFile.OpenReadStream();
            var preview = await backup.PreviewRestoreAsync(stream, backupFile.FileName, actor);
            if (!preview.Success) return Results.BadRequest(new { error = "backup_validation_failed", errors = preview.Errors });
            return Results.Ok(new
            {
                preview.Success, preview.FileName, preview.FileSize, preview.RestoreSessionId,
                collections = preview.Collections.Select(item => new
                {
                    item.Collection, item.LabelAr, item.DocCount, item.SizeBytes, item.Selected
                }),
                preview.Errors
            });
        }).RequireAuthorization("MobileBearer").DisableAntiforgery().RequireRateLimiting("mobile-login");

        endpoints.MapPost("/api/v1/mobile/platform/backups/restore/execute", async (
            MobileBackupRestoreRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] BackupService backup, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.RestoreBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.RestoreSessionId) || request.RestoreSessionId.Length > 64 ||
                request.Collections is null || request.Collections.Count == 0 ||
                request.Collections.Count > BackupService.GetKnownCollections().Count ||
                request.Collections.Distinct(StringComparer.Ordinal).Count() != request.Collections.Count)
                return Results.BadRequest(new { error = "invalid_restore_request" });

            var result = await backup.RestoreSessionAsync(request.RestoreSessionId,
                request.Collections, request.Overwrite, actor);
            return result.Success ? Results.Ok(result) : Results.Conflict(result);
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

        endpoints.MapGet("/api/v1/mobile/platform/backups/{fileName}/download", async (
            string fileName, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.DownloadBackup, ct))
                return Results.Forbid();
            var path = await scheduled.GetBackupFilePathAsync(env, fileName);
            if (path is null) return Results.NotFound();
            try
            {
                var bytes = BackupFileProtector.Unprotect(await File.ReadAllBytesAsync(path, ct));
                return Results.File(bytes, "application/zip", fileName);
            }
            catch (System.Security.Cryptography.CryptographicException)
            {
                return Results.Problem(title: "Backup file integrity check failed",
                    statusCode: StatusCodes.Status500InternalServerError);
            }
        }).RequireAuthorization("MobileBearer");

        endpoints.MapDelete("/api/v1/mobile/platform/backups/{fileName}", async (
            string fileName, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.DeleteBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            var deleted = await scheduled.DeleteBackupAsync(env, fileName, actor);
            return deleted ? Results.NoContent() : Results.NotFound();
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPut("/api/v1/mobile/platform/backups/schedule", async (
            ScheduledBackupSettings request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            try
            {
                await scheduled.SaveSettingsAsync(request, actor);
                return Results.Ok(new { saved = true });
            }
            catch (ArgumentException)
            {
                return Results.BadRequest(new { error = "invalid_backup_schedule" });
            }
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/platform/backups/schedule/run", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] ScheduledBackupService scheduled, IWebHostEnvironment env, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessSystemAsync(user, AdminPermissions.CreateBackup, ct))
                return Results.Forbid();
            await scheduled.RunScheduledBackupAsync(env, forceRun: true);
            return Results.Ok(new { started = true });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

    }

    private static MobileContextDto ToContext(AuthResult result, string? building = null, string? apartment = null) =>
    new(result.Role ?? "", result.Name ?? "", building ?? result.BuildingIds.FirstOrDefault(),
        apartment ?? result.ApartmentId, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid);

    private static MobileTenantBillingSummaryDto MapTenantBilling(TenantBillingSummary summary) =>
        new(summary.TenantName, summary.TenantKey, summary.TenantRole, summary.PlanName,
            summary.SubscriptionStatus.ToString(), summary.BillingCycle.ToString(),
            summary.MonthlyPrice, summary.QuarterlyPrice, summary.SemiAnnualPrice, summary.AnnualPrice,
            summary.CurrentPrice, summary.CurrencyCode,
            DateTime.SpecifyKind(summary.PeriodStartUtc, DateTimeKind.Utc),
            DateTime.SpecifyKind(summary.PeriodEndUtc, DateTimeKind.Utc),
            summary.TrialEndsAtUtc,
            summary.AvailablePlans.Select(item => new MobileTenantBillingPlanDto(
                item.PlanId, item.Name, item.CurrencyCode, item.MonthlyPrice, item.QuarterlyPrice,
                item.SemiAnnualPrice, item.AnnualPrice)).ToArray(),
            summary.Payments.Select(item => new MobileTenantPaymentDto(
                item.PaymentId, item.Amount, item.CurrencyCode, item.Method.ToString(),
                item.BillingCycle.ToString(), item.Status.ToString(), item.ExternalReference,
                new DateTimeOffset(DateTime.SpecifyKind(item.SubmittedAtUtc, DateTimeKind.Utc)),
                item.ReviewedAtUtc.HasValue
                    ? new DateTimeOffset(DateTime.SpecifyKind(item.ReviewedAtUtc.Value, DateTimeKind.Utc))
                    : null,
                item.PaymentProofId)).ToArray());

    private static IEnumerable<MobileContextDto> ToContexts(AuthResult result)
{
    if (result.Role == "resident" && result.ResidentScopes.Count > 0)
        return result.ResidentScopes.Select(s => new MobileContextDto(result.Role, result.Name ?? "",
            s.BuildingId, s.ApartmentId, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid));
    return result.BuildingIds.Select(b => new MobileContextDto(result.Role ?? "", result.Name ?? "",
        b, null, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid));
}

    private static MobileNotificationsPageResponse ToNotificationPage(PagedResult<Notification> result, int unread) =>
    new(result.Items.Select(item => new MobileNotificationDto(
        item.Id,
        DateTimeOffset.TryParse(item.Ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var created) ? created : DateTimeOffset.MinValue,
        item.Type, item.Title, item.Body, item.Read,
        DateTimeOffset.TryParse(item.ReadAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var readAt) ? readAt : null)).ToArray(),
        result.CurrentPage, result.PageSize, result.TotalItems, result.TotalPages, unread);

    private static MobileMaintenanceDto ToMaintenanceDto(MaintenanceRecord item) =>
    new(item.Id, item.Title, item.Description, item.Date, item.Status, item.Vendor, item.Cost, item.AddedToExpense);

    private static MobileMaintenancePageResponse ToMaintenancePage(PagedResult<MaintenanceRecord> result) =>
    new(result.Items.Select(ToMaintenanceDto).ToArray(), result.CurrentPage, result.PageSize,
        result.TotalItems, result.TotalPages);
}

/// <summary>Creates short-lived access tokens and cryptographically random refresh tokens.</summary>
public sealed class MobileTokenIssuer(SymmetricSecurityKey key, string issuer, string audience, int accessMinutes)
{
    /// <summary>Creates a signed access token and a new refresh token for the selected account context.</summary>
    public (string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc) Create(AuthResult auth, MobileContextDto context, DateTimeOffset? mfaVerifiedAtUtc = null)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(accessMinutes);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, auth.Uid ?? ""), new(ClaimTypes.Name, auth.Name ?? ""),
            new(ClaimTypes.Role, auth.Role ?? ""), new("security_stamp", auth.SecurityStamp ?? ""),
            new("securityStamp", auth.SecurityStamp ?? ""), new("context_role", context.Role)
        };
        if (!string.IsNullOrWhiteSpace(auth.Email)) claims.Add(new(ClaimTypes.Email, auth.Email));
        if (context.BuildingId is not null) claims.Add(new("building_id", context.BuildingId));
        if (context.ApartmentId is not null) claims.Add(new("apartment_id", context.ApartmentId));
        if (context.TenantId is not null) claims.Add(new("tenant_id", context.TenantId.Value.ToString("D")));
        if (mfaVerifiedAtUtc.HasValue) claims.Add(new("mfaVerifiedAtUtc", mfaVerifiedAtUtc.Value.UtcDateTime.ToString("O", CultureInfo.InvariantCulture)));
        claims.AddRange(context.Permissions.Select(p => new Claim("perm", p)));
        var jwt = new JwtSecurityToken(issuer, audience, claims, now, expires,
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return (new JwtSecurityTokenHandler().WriteToken(jwt),
            Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)),
            new DateTimeOffset(expires, TimeSpan.Zero));
    }
}

/// <summary>Persists hashed mobile refresh sessions in the application database.</summary>
public sealed class MobileSessionStore(IDbContextFactory<AppDbContext> dbFactory)
{
    /// <summary>Checks whether the mobile session schema is installed.</summary>
    public async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        var ready = await db.Database.SqlQuery<int>($"SELECT CASE WHEN OBJECT_ID(N'dbo.MobileRefreshSessions', N'U') IS NULL THEN 0 ELSE 1 END AS Value").SingleAsync(ct);
        return ready == 1;
    }

    /// <summary>Creates a refresh session for an authenticated device.</summary>
    public async Task CreateAsync(AuthResult auth, MobileContextDto context, string deviceId,
        string refreshToken, DateTimeOffset expires, CancellationToken ct, DateTimeOffset? mfaVerifiedAtUtc = null)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.MobileRefreshSessions
              (SessionId,AccountId,DeviceId,TokenHash,CreatedAtUtc,ExpiresAtUtc,BuildingId,ApartmentId,
               Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc)
            VALUES ({Guid.NewGuid()},{auth.Uid!},{deviceId},{Hash(refreshToken)},SYSUTCDATETIME(),{expires.UtcDateTime},
                    {context.BuildingId ?? string.Empty},{context.ApartmentId},{context.Role},{auth.SecurityStamp ?? ""},
                    {auth.Email ?? ""},{auth.Name ?? ""},{context.TenantId},{JsonSerializer.Serialize(context.Permissions)},
                    {mfaVerifiedAtUtc?.UtcDateTime})
            """, ct);
    }

    /// <summary>Validates and rotates a refresh token while preventing token reuse.</summary>
    public async Task<RefreshSession?> RotateAsync(string token, string device, DateTimeOffset now, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var hash = Hash(token);
        var row = await db.Database.SqlQuery<RefreshSession>($"""
            SELECT TOP(1) SessionId,AccountId,DeviceId,BuildingId,ApartmentId,Role,SecurityStamp,Email,
                   DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc
            FROM dbo.MobileRefreshSessions WITH(UPDLOCK,HOLDLOCK)
            WHERE TokenHash={hash} AND RevokedAtUtc IS NULL AND ExpiresAtUtc>{now.UtcDateTime}
            """).FirstOrDefaultAsync(ct);

        if (row is null)
        {
            var replayAccount = await db.Database.SqlQuery<string>($"""
                SELECT TOP(1) AccountId AS Value FROM dbo.MobileRefreshSessions
                WHERE TokenHash={hash} AND RevokedAtUtc IS NOT NULL
                """).FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(replayAccount))
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId={replayAccount} AND RevokedAtUtc IS NULL", ct);
                await tx.CommitAsync(ct);
            }
            else await tx.RollbackAsync(ct);
            return null;
        }

        if (!string.Equals(row.DeviceId, device, StringComparison.Ordinal))
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId={row.AccountId} AND RevokedAtUtc IS NULL", ct);
            await tx.CommitAsync(ct);
            return null;
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE SessionId={row.SessionId}", ct);
        await tx.CommitAsync(ct);
        return row with { MfaVerifiedAtUtc = row.MfaVerifiedAtUtc is null ? null : new DateTimeOffset(DateTime.SpecifyKind(row.MfaVerifiedAtUtc.Value.UtcDateTime, DateTimeKind.Utc), TimeSpan.Zero) };
    }

    /// <summary>Completes an atomic refresh-token rotation.</summary>
    public async Task CompleteRotationAsync(RefreshSession old, string newToken, DateTimeOffset expires, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.MobileRefreshSessions
              (SessionId,AccountId,DeviceId,TokenHash,CreatedAtUtc,ExpiresAtUtc,BuildingId,ApartmentId,
               Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc)
            VALUES ({Guid.NewGuid()},{old.AccountId},{old.DeviceId},{Hash(newToken)},SYSUTCDATETIME(),{expires.UtcDateTime},
                    {old.BuildingId ?? string.Empty},{old.ApartmentId},{old.Role},{old.SecurityStamp},{old.Email},
                    {old.DisplayName},{old.TenantId},{old.PermissionsJson},{old.MfaVerifiedAtUtc?.UtcDateTime})
            """, ct);
    }

    /// <summary>Revokes a single refresh token.</summary>
    public async Task RevokeAsync(string token, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE TokenHash={Hash(token)} AND RevokedAtUtc IS NULL", ct);
    }

    /// <summary>Revokes all active refresh sessions belonging to an account.</summary>
    public async Task RevokeAccountAsync(string account, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId={account} AND RevokedAtUtc IS NULL", ct);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}
/// <summary>Represents a persisted mobile refresh-session record.</summary>
public sealed record RefreshSession(Guid SessionId, string AccountId, string DeviceId, string? BuildingId,
    string? ApartmentId, string Role, string SecurityStamp, string Email, string DisplayName,
    Guid? TenantId, string PermissionsJson, DateTimeOffset? MfaVerifiedAtUtc)
{
    /// <summary>Rehydrates the authenticated identity snapshot stored with the session.</summary>
    public AuthResult ToAuthResult()
    {
        var permissions = JsonSerializer.Deserialize<List<string>>(PermissionsJson) ?? [];
        var result = AuthResult.Ok(AccountId, Role, Email, DisplayName,
            BuildingId is null ? [] : [BuildingId], ApartmentId, permissions: permissions);
        result.Success = true;
        result.UsesTargetIdentity = true;
        result.SecurityStamp = SecurityStamp;
        result.TenantId = TenantId;
        return result;
    }
}

/// <summary>Creates or updates a financial category in the authenticated building context.</summary>
public sealed record MobileFinanceCategoryRequest(bool IsExpense, string Name, string? Color, bool Active = true);
/// <summary>Defines the display order for financial categories in the authenticated building context.</summary>
public sealed record MobileFinanceCategoryOrderRequest(bool IsExpense, List<string> Ids);

/// <summary>Mobile request for creating or updating a platform language.</summary>
public sealed record MobileLanguageSaveRequest(string Culture, string EnglishName, string NativeName,
    string Direction, string? FallbackCulture, string? Flag, bool Enabled, bool IsDefault, int SortOrder);
/// <summary>Mobile request for saving one localized translation.</summary>
public sealed record MobileTranslationSaveRequest(string Key, string? Category, string? SourceGroup,
    string? Description, string Culture, string Value);
/// <summary>Mobile request for importing a bounded batch of translations.</summary>
public sealed record MobileTranslationImportRequest(List<TranslationImportRow> Rows);

/// <summary>Replaces the permission profile of a managed administrator.</summary>
public sealed record MobilePermissionUpdateRequest(List<string> Permissions);

/// <summary>Requested collections for a mobile platform backup.</summary>
public sealed record MobileBackupCreateRequest(List<string> Collections);
/// <summary>Reviewed restore session and selected collections for a mobile platform restore.</summary>
public sealed record MobileBackupRestoreRequest(string RestoreSessionId, List<string> Collections, bool Overwrite);

/// <summary>Submits a resident phone correction request for administrative review.</summary>
public sealed record MobilePhoneCorrectionSubmitRequest(string RequestedPhone);
/// <summary>Approves or rejects a resident phone correction request with an audit reason.</summary>
public sealed record MobilePhoneCorrectionReviewRequest(bool Approve, string Reason);
