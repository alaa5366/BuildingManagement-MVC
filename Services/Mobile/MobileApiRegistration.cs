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
public static partial class MobileApiRegistration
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
services.AddScoped<OcrService>();
services.AddScoped<TransactionParser>();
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
        MapGeneralEndpoints1(endpoints);
        MapAuthEndpoints2(endpoints, refreshDays);
        MapBuildingManagementEndpoints3(endpoints);
        MapMobileApartmentAccessEndpoints(endpoints, config, environment);
        MapMobileWhatsAppManagementEndpoints(endpoints, config, environment);
        MapMediaEndpoints4(endpoints);
        MapResidentEndpoints5(endpoints);
        MapSettingsEndpoints6(endpoints);
        MapAccountsEndpoints7(endpoints);
        MapPlatformBuildingsEndpoints8(endpoints);
        MapPlatformEndpoints9(endpoints);
        MapPaymentsEndpoints10(endpoints);
        MapAuditEndpoints11(endpoints);
        MapMediaEndpoints12(endpoints);
        MapMobileDvrDeleteEndpoint(endpoints);
        MapMobileInvoiceQrEndpoint(endpoints, config, environment);
        MapMobileInvoiceWhatsAppEndpoint(endpoints, config, environment);
        MapMobileIssuedInvoiceQrEndpoint(endpoints, config, environment);
        MapPlansEndpoints13(endpoints);
        MapTenantBillingEndpoints14(endpoints);
        MapPlatformBuildingsEndpoints15(endpoints);
        MapTenantsEndpoints16(endpoints);
        MapPlatformEndpoints17(endpoints);
        MapServicesEndpoints18(endpoints);
        MapWalletEndpoints19(endpoints);
        MapWalletEndpoints20(endpoints, config, environment);
        MapPollsEndpoints21(endpoints);
        MapWalletEndpoints22(endpoints);
        MapMobileReceiptOcrEndpoint(endpoints);
        MapFinanceEndpoints23(endpoints);
        MapLanguagesEndpoints24(endpoints, environment);
        MapPermissionsEndpoints25(endpoints);
        MapResidentEndpoints26(endpoints);
        MapBackupsEndpoints27(endpoints);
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
        var result = await RotateCoreAsync<object?>(token, device, now, null, ct);
        return result?.Session;
    }

    /// <summary>
    /// Rotates a refresh token atomically: <paramref name="issue"/> runs inside the same transaction
    /// that revokes the old session, and its new token is inserted before the single commit, so a
    /// failure while issuing/revalidating never logs the device out (finding DB12).
    /// </summary>
    public Task<(RefreshSession Session, TResult Issued)?> RotateAtomicAsync<TResult>(
        string token,
        string device,
        DateTimeOffset now,
        Func<RefreshSession, CancellationToken, Task<(TResult Issued, string RefreshToken, DateTimeOffset Expires)>> issue,
        CancellationToken ct) => RotateCoreAsync(token, device, now, issue, ct);

    private async Task<(RefreshSession Session, TResult Issued)?> RotateCoreAsync<TResult>(
        string token,
        string device,
        DateTimeOffset now,
        Func<RefreshSession, CancellationToken, Task<(TResult Issued, string RefreshToken, DateTimeOffset Expires)>>? issue,
        CancellationToken ct)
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

        var normalized = row with
        {
            MfaVerifiedAtUtc = row.MfaVerifiedAtUtc is null
                ? null
                : new DateTimeOffset(DateTime.SpecifyKind(row.MfaVerifiedAtUtc.Value.UtcDateTime, DateTimeKind.Utc), TimeSpan.Zero)
        };
        TResult issued = default!;
        if (issue is not null)
        {
            var (result, newToken, expires) = await issue(normalized, ct);
            issued = result;
            await InsertSessionAsync(db, normalized, newToken, expires, ct);
        }

        await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE SessionId={row.SessionId}", ct);
        await tx.CommitAsync(ct);
        return (normalized, issued);
    }

    private static async Task InsertSessionAsync(
        AppDbContext db, RefreshSession session, string refreshToken, DateTimeOffset expires, CancellationToken ct) =>
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT dbo.MobileRefreshSessions
              (SessionId,AccountId,DeviceId,TokenHash,CreatedAtUtc,ExpiresAtUtc,BuildingId,ApartmentId,
               Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc)
            VALUES ({Guid.NewGuid()},{session.AccountId},{session.DeviceId},{Hash(refreshToken)},SYSUTCDATETIME(),{expires.UtcDateTime},
                    {session.BuildingId ?? string.Empty},{session.ApartmentId},{session.Role},{session.SecurityStamp},{session.Email},
                    {session.DisplayName},{session.TenantId},{session.PermissionsJson},{session.MfaVerifiedAtUtc?.UtcDateTime})
            """, ct);

    /// <summary>Completes a refresh-token rotation by inserting the replacement session.</summary>
    public async Task CompleteRotationAsync(RefreshSession old, string newToken, DateTimeOffset expires, CancellationToken ct)
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        await InsertSessionAsync(db, old, newToken, expires, ct);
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
