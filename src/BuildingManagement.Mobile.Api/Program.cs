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
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);
var appDb = builder.Configuration.GetConnectionString("Default")
    ?? builder.Configuration.GetConnectionString("BuildingManagement");
// Mobile refresh sessions and MFA challenges live in the same application database.
var sessionsDb = appDb;
var signingKey = builder.Configuration["Jwt:SigningKey"];
var encryptionSecret = builder.Configuration["Encryption:SecretKey"];
if (string.IsNullOrWhiteSpace(appDb)) throw new InvalidOperationException("ConnectionStrings:BuildingManagement must be configured outside source control.");
if (string.IsNullOrWhiteSpace(signingKey) || Encoding.UTF8.GetByteCount(signingKey) < 32) throw new InvalidOperationException("Jwt:SigningKey must contain at least 32 UTF-8 bytes and must be stored as a secret.");
if (string.IsNullOrWhiteSpace(encryptionSecret)) throw new InvalidOperationException("Encryption:SecretKey must match the existing BuildingManagement encryption key and must be stored as a secret.");

var issuer = builder.Configuration["MobileApi:Issuer"] ?? "BuildingManagement.Mobile.Api";
var audience = builder.Configuration["MobileApi:Audience"] ?? "BuildingManagement.Mobile";
var accessMinutes = Math.Clamp(builder.Configuration.GetValue("MobileApi:AccessTokenMinutes", 10), 5, 30);
var refreshDays = Math.Clamp(builder.Configuration.GetValue("MobileApi:RefreshTokenDays", 30), 1, 90);
var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));

builder.Services.AddDbContextFactory<AppDbContext>(o => o.UseSqlServer(appDb, sql => sql.EnableRetryOnFailure(3)));
builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
builder.Services.AddScoped<IdentityAccountAuthenticationService>();
builder.Services.AddScoped<MobileAuthenticationService>();
builder.Services.AddScoped<MobileRequestAuthorizer>();
builder.Services.AddScoped<TenantFeatureEntitlementService>();
builder.Services.AddScoped<TargetNotificationsService>();
builder.Services.AddScoped<TargetMaintenanceService>();
builder.Services.AddScoped<TargetWalletReadService>();
builder.Services.AddScoped<TargetDepositWorkflowService>();
builder.Services.AddScoped<TargetAccountIdentityResolver>();
builder.Services.AddScoped<InvoiceService>();
builder.Services.AddSingleton<InvoicePdfService>();
builder.Services.AddSingleton<QrSecurityService>();
builder.Services.AddSingleton<CloudinaryService>();
builder.Services.AddScoped<WalletReceiptAccessService>();
builder.Services.AddScoped<TargetPollsService>();
builder.Services.AddSingleton<IAuditLogger, AuditLogger>();
builder.Services.AddSingleton<LanguageAdministrationService>();
builder.Services.AddSingleton(TimeProvider.System);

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

var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    dataProtectionKeysPath = builder.Environment.IsDevelopment()
        ? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "keys"))
        : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "private",
            "BuildingManagement", "DataProtection-Keys"));
}
Directory.CreateDirectory(dataProtectionKeysPath);
var dataProtectionKeyHolder = new DataProtectionKeyHolder(encryptionSecret);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
    .SetApplicationName("BuildingManagement");
builder.Services.Configure<KeyManagementOptions>(options =>
    options.XmlEncryptor = new AesGcmXmlEncryptor(dataProtectionKeyHolder.Key));
builder.Services.AddSingleton<IEncryptionService, AesEncryptionService>();
builder.Services.AddSingleton<TwoFactorService>();
builder.Services.AddSingleton(new MobileMfaChallengeStore(sessionsDb));
builder.Services.AddSingleton(new MobileSessionStore(sessionsDb));
builder.Services.AddSingleton(new MobileTokenIssuer(key, issuer, audience, accessMinutes));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true, ValidIssuer = issuer,
        ValidateAudience = true, ValidAudience = audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = key,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = ClaimTypes.Name, RoleClaimType = ClaimTypes.Role
    };
});
builder.Services.AddAuthorization();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("mobile-login", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true, PermitLimit = 8, Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0, QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));
    options.AddPolicy("mobile-refresh", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            AutoReplenishment = true, PermitLimit = 20, Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0, QueueProcessingOrder = QueueProcessingOrder.OldestFirst
        }));
});
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    var origins = builder.Configuration.GetSection("MobileApi:CorsOrigins").Get<string[]>() ?? [];
    if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddHealthChecks();
builder.Services.AddProblemDetails();

var app = builder.Build();
await app.Services.GetRequiredService<LanguageAdministrationService>().RefreshRuntimeAsync();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (MobileSessionStore store, CancellationToken ct) =>
    await store.IsReadyAsync(ct)
        ? Results.Ok(new { status = "ready" })
        : Results.Json(new { status = "not_ready", reason = "mobile_session_schema_missing" }, statusCode: StatusCodes.Status503ServiceUnavailable));
app.MapGet("/api/v1/mobile/info", () => Results.Ok(new
{
    name = "BuildingManagement Mobile API", version = "v1",
    supportedCultures = new[] { "ar", "en", "fr", "de" },
    roles = new[] { "resident", "admin", "superadmin" }
}));

app.MapPost("/api/v1/mobile/auth/login", async (
    MobileLoginRequest request, MobileAuthenticationService auth, MobileTokenIssuer tokens,
    MobileSessionStore sessions, MobileMfaChallengeStore mfaChallenges, TwoFactorService twoFactor,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Identifier) || string.IsNullOrWhiteSpace(request.Credential) ||
        request.Credential.Length > 256 || request.Identifier.Length > 256 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["بيانات الدخول غير صحيحة."] });

    if (string.IsNullOrWhiteSpace(request.Role))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = ["اختر نوع الحساب."] });
    var matches = await auth.AuthenticateAsync(request, ct);
    if (matches.Count == 0) return Results.Problem(title: "Invalid credentials", statusCode: StatusCodes.Status401Unauthorized);

    if (request.Role.Equals("superadmin", StringComparison.OrdinalIgnoreCase))
    {
        var superAdmin = matches.SingleOrDefault();
        if (superAdmin is null || !superAdmin.UsesTargetIdentity ||
            string.IsNullOrWhiteSpace(superAdmin.Uid) || string.IsNullOrWhiteSpace(superAdmin.SecurityStamp) ||
            !await auth.IsContextStillAuthorizedAsync(superAdmin, ct))
            return Results.Unauthorized();

        // SuperAdmin MFA is mandatory. Never issue a platform token when MFA is not enrolled.
        if (!await twoFactor.IsEnabledAsync(superAdmin.Uid, ct))
            return Results.Problem(title: "MFA enrollment required",
                detail: "A platform SuperAdmin must enroll an authenticator before mobile access is enabled.",
                statusCode: StatusCodes.Status403Forbidden);

        var platformContext = new MobileContextDto("superadmin", superAdmin.Name ?? "", null, null, null,
            superAdmin.Permissions.ToArray());
        var challengeToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        await mfaChallenges.CreateAsync(superAdmin, platformContext, request.DeviceId, challengeToken,
            DateTimeOffset.UtcNow.AddMinutes(5), ct);
        return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, platformContext,
            [platformContext], RequiresContextSelection: false, RequiresMfa: true, MfaChallengeToken: challengeToken));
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

app.MapPost("/api/v1/mobile/auth/mfa/verify", async (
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

app.MapPost("/api/v1/mobile/auth/refresh", async (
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

app.MapPost("/api/v1/mobile/auth/logout", async (MobileLogoutRequest request, MobileSessionStore sessions, CancellationToken ct) =>
{
    if (!string.IsNullOrWhiteSpace(request.RefreshToken)) await sessions.RevokeAsync(request.RefreshToken, ct);
    return Results.NoContent();
});

app.MapGet("/api/v1/mobile/me", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> factory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();

    var accountIdValue = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (!Guid.TryParse(accountIdValue, out var accountId)) return Results.Unauthorized();

    await using var db = await factory.CreateDbContextAsync(ct);
    var displayName = await (
        from account in db.UserAccounts.AsNoTracking()
        join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
        where account.AccountId == accountId && !person.IsArchived
        select person.DisplayName).SingleOrDefaultAsync(ct);

    if (string.IsNullOrWhiteSpace(displayName) || Guid.TryParse(displayName, out _))
        displayName = user.FindFirstValue(ClaimTypes.Name);
    if (string.IsNullOrWhiteSpace(displayName) || Guid.TryParse(displayName, out _))
        displayName = "مستخدم";

    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    string? buildingName = null;
    string? buildingNumber = null;
    int? apartmentNumber = null;
    string? apartmentLabel = null;
    string? floorLabel = null;

    if (!string.IsNullOrWhiteSpace(buildingId))
    {
        var building = await db.Buildings.AsNoTracking()
            .Where(item => item.Id == buildingId)
            .Select(item => new { item.Name, item.BuildingNumber })
            .SingleOrDefaultAsync(ct);
        buildingName = building?.Name;
        buildingNumber = building?.BuildingNumber;
    }

    if (!string.IsNullOrWhiteSpace(buildingId) && !string.IsNullOrWhiteSpace(apartmentId))
    {
        var apartment = await (
            from item in db.Apartments.AsNoTracking()
            join floor in db.Floors.AsNoTracking()
                on new { item.BuildingId, item.FloorId } equals new { floor.BuildingId, FloorId = floor.Id } into floorRows
            from floor in floorRows.DefaultIfEmpty()
            where item.BuildingId == buildingId && item.Id == apartmentId
            select new { item.Number, item.Label, FloorLabel = floor == null ? null : floor.Label }).SingleOrDefaultAsync(ct);
        apartmentNumber = apartment?.Number;
        apartmentLabel = apartment?.Label;
        floorLabel = apartment?.FloorLabel;
    }

    return Results.Ok(new MobileMeResponse(
        accountId.ToString("D"), displayName,
        user.FindFirstValue(ClaimTypes.Role) ?? "", buildingId, apartmentId,
        Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ? tenantId : null,
        user.FindAll("perm").Select(x => x.Value).ToArray(),
        buildingName, buildingNumber, apartmentNumber, apartmentLabel, floorLabel));
}).RequireAuthorization();

app.MapGet("/api/v1/mobile/superadmin/overview", async (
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
}).RequireAuthorization();
app.MapGet("/api/v1/mobile/superadmin/subscriptions", async (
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
}).RequireAuthorization();
app.MapGet("/api/v1/mobile/notifications", async (
    ClaimsPrincipal user, int page, int pageSize, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId) || !await access.CanAccessAsync(user, "notification.self.read", ct))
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/notifications/{id}/read", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var recipientType = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase) ? "resident" :
        string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ? "admin" : "";
    var permission = recipientType == "resident" ? "notification.self.read" :
        recipientType == "admin" ? "notification.dispatch" : "";
    if (string.IsNullOrEmpty(permission) || !await access.CanAccessAsync(user, permission, ct))
        return Results.Forbid();
    var apartmentId = recipientType == "resident" ? user.FindFirstValue("apartment_id") : null;
    if (recipientType == "resident" && string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
    var marked = await notifications.MarkReadAsync(buildingId, id, recipientType, apartmentId, ct);
    return marked ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/announcements", async (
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["announcement"] = ["عنوان الإعلان ومحتواه مطلوبان وبحدود الطول المسموح."] });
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
}).RequireAuthorization();

app.MapGet("/api/v1/mobile/maintenance", async (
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/maintenance", async (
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["بيانات طلب الصيانة غير صحيحة."] });
    var created = await maintenance.CreateResidentRequestAsync(
        buildingId, apartmentId, accountId, request.Title, request.Description, request.Category, ct);
    return created is null ? Results.NotFound() : Results.Ok(ToMaintenanceDto(created));
}).RequireAuthorization();

app.MapPatch("/api/v1/mobile/maintenance/{id}/status", async (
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["بيانات الحالة غير صحيحة."] });
    try
    {
        var updated = await maintenance.UpdateStatusAsync(
            buildingId, id, request.Status, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "admin",
            request.Reason, ct);
        return updated is null ? Results.NotFound() : Results.Ok(ToMaintenanceDto(updated));
    }
    catch (ArgumentException)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["status"] = ["حالة الصيانة غير مدعومة."] });
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization();
app.MapGet("/api/v1/mobile/wallet", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet,
    CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
        var snapshot = await wallet.GetApartmentAsync(buildingId, apartmentId, cancellationToken: ct);
        return Results.Ok(new MobileResidentWalletResponse(snapshot.Balance,
            snapshot.Transactions.Select(x => new MobileWalletTransactionDto(
                x.Id, x.Type, x.Status, x.Amount, x.Note, x.CreatedAt)).ToArray(),
            snapshot.PendingDeposits.Select(x => new MobileWalletPendingDepositDto(
                x.Id, x.Number, x.Amount, x.Note, x.Status, x.CreatedAt)).ToArray()));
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/invoices/issue", async (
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
}).RequireAuthorization();

app.MapGet("/api/v1/mobile/invoices/{month}/pdf", async (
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
        var webBaseUrl = builder.Configuration["MobileApi:WebBaseUrl"];
        if (string.IsNullOrWhiteSpace(webBaseUrl) ||
            !Uri.TryCreate(webBaseUrl, UriKind.Absolute, out var webBaseUri) ||
            (webBaseUri.Scheme != Uri.UriSchemeHttps &&
             !(builder.Environment.IsDevelopment() && webBaseUri.Scheme == Uri.UriSchemeHttp)))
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/deposits", async (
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
}).RequireAuthorization();

app.MapGet("/api/v1/mobile/deposits/history", async (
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
}).RequireAuthorization();
app.MapGet("/api/v1/mobile/deposits/pending", async (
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/deposits/{id:guid}/receipt", async (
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
}).RequireAuthorization().WithMetadata(
    new Microsoft.AspNetCore.Mvc.RequestSizeLimitAttribute(15 * 1024 * 1024),
    new Microsoft.AspNetCore.Mvc.RequestFormLimitsAttribute { MultipartBodyLengthLimit = 15 * 1024 * 1024 });

app.MapGet("/api/v1/mobile/deposits/{id:guid}/receipt", async (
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
}).RequireAuthorization();

app.MapGet("/api/v1/mobile/polls", async (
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/polls/{id}/vote", async (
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
}).RequireAuthorization();

app.MapPost("/api/v1/mobile/polls", async (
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
}).RequireAuthorization();

app.MapPatch("/api/v1/mobile/polls/{id}/status", async (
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
}).RequireAuthorization();
app.MapPost("/api/v1/mobile/deposits/{id:guid}/cancel", async (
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
}).RequireAuthorization();
app.MapPost("/api/v1/mobile/deposits/{id:guid}/reverse", async (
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
}).RequireAuthorization();
app.MapPost("/api/v1/mobile/deposits/{id:guid}/confirm", async (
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
}).RequireAuthorization();

app.Run();

static MobileContextDto ToContext(AuthResult result, string? building = null, string? apartment = null) =>
    new(result.Role ?? "", result.Name ?? "", building ?? result.BuildingIds.FirstOrDefault(),
        apartment ?? result.ApartmentId, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid);

static IEnumerable<MobileContextDto> ToContexts(AuthResult result)
{
    if (result.Role == "resident" && result.ResidentScopes.Count > 0)
        return result.ResidentScopes.Select(s => new MobileContextDto(result.Role, result.Name ?? "",
            s.BuildingId, s.ApartmentId, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid));
    return result.BuildingIds.Select(b => new MobileContextDto(result.Role ?? "", result.Name ?? "",
        b, null, result.TenantId, result.Permissions.ToArray(), AccountContextId: result.Uid));
}

static MobileNotificationsPageResponse ToNotificationPage(PagedResult<Notification> result, int unread) =>
    new(result.Items.Select(item => new MobileNotificationDto(
        item.Id,
        DateTimeOffset.TryParse(item.Ts, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var created) ? created : DateTimeOffset.MinValue,
        item.Type, item.Title, item.Body, item.Read,
        DateTimeOffset.TryParse(item.ReadAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var readAt) ? readAt : null)).ToArray(),
        result.CurrentPage, result.PageSize, result.TotalItems, result.TotalPages, unread);

static MobileMaintenanceDto ToMaintenanceDto(MaintenanceRecord item) =>
    new(item.Id, item.Title, item.Description, item.Date, item.Status, item.Vendor, item.Cost, item.AddedToExpense);

static MobileMaintenancePageResponse ToMaintenancePage(PagedResult<MaintenanceRecord> result) =>
    new(result.Items.Select(ToMaintenanceDto).ToArray(), result.CurrentPage, result.PageSize,
        result.TotalItems, result.TotalPages);

public sealed class MobileTokenIssuer(SymmetricSecurityKey key, string issuer, string audience, int accessMinutes)
{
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

public sealed class MobileSessionStore(string connectionString)
{
    private async Task<SqlConnection> OpenAsync(CancellationToken ct)
    {
        var c = new SqlConnection(connectionString);
        await c.OpenAsync(ct);
        return c;
    }

    public async Task<bool> IsReadyAsync(CancellationToken ct)
    {
        await using var c = await OpenAsync(ct);
        await using var cmd = new SqlCommand("SELECT CASE WHEN OBJECT_ID(N'dbo.MobileRefreshSessions', N'U') IS NULL THEN 0 ELSE 1 END", c);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct)) == 1;
    }

    public async Task CreateAsync(AuthResult auth, MobileContextDto context, string deviceId,
        string refreshToken, DateTimeOffset expires, CancellationToken ct, DateTimeOffset? mfaVerifiedAtUtc = null)
    {
        const string sql = """
            INSERT dbo.MobileRefreshSessions
              (SessionId,AccountId,DeviceId,TokenHash,CreatedAtUtc,ExpiresAtUtc,BuildingId,ApartmentId,
               Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc)
            VALUES (@id,@account,@device,@hash,SYSUTCDATETIME(),@expires,@building,@apartment,
                    @role,@stamp,@email,@name,@tenant,@permissions,@mfaVerifiedAt)
            """;
        await using var c = await OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, c);
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("@account", auth.Uid!);
        cmd.Parameters.AddWithValue("@device", deviceId);
        cmd.Parameters.AddWithValue("@hash", Hash(refreshToken));
        cmd.Parameters.AddWithValue("@expires", expires.UtcDateTime);
        cmd.Parameters.AddWithValue("@building", context.BuildingId ?? string.Empty);
        cmd.Parameters.AddWithValue("@apartment", (object?)context.ApartmentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@role", context.Role);
        cmd.Parameters.AddWithValue("@stamp", auth.SecurityStamp ?? "");
        cmd.Parameters.AddWithValue("@email", auth.Email ?? "");
        cmd.Parameters.AddWithValue("@name", auth.Name ?? "");
        cmd.Parameters.AddWithValue("@tenant", (object?)context.TenantId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@permissions", JsonSerializer.Serialize(context.Permissions));
        cmd.Parameters.AddWithValue("@mfaVerifiedAt", (object?)mfaVerifiedAtUtc?.UtcDateTime ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task<RefreshSession?> RotateAsync(string token, string device, DateTimeOffset now, CancellationToken ct)
    {
        await using var c = await OpenAsync(ct);
        await using var tx = (SqlTransaction)await c.BeginTransactionAsync(ct);
        const string sql = """
            SELECT TOP(1) SessionId,AccountId,DeviceId,BuildingId,ApartmentId,Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc
            FROM dbo.MobileRefreshSessions WITH(UPDLOCK,HOLDLOCK)
            WHERE TokenHash=@hash AND RevokedAtUtc IS NULL AND ExpiresAtUtc>@now
            """;
        await using var cmd = new SqlCommand(sql, c, tx);
        cmd.Parameters.AddWithValue("@hash", Hash(token));
        cmd.Parameters.AddWithValue("@now", now.UtcDateTime);
        await using var reader = await cmd.ExecuteReaderAsync(ct);
        if (!await reader.ReadAsync(ct))
        {
            await reader.DisposeAsync();
            await using var replayLookup = new SqlCommand(
                "SELECT TOP(1) AccountId FROM dbo.MobileRefreshSessions WHERE TokenHash=@hash AND RevokedAtUtc IS NOT NULL", c, tx);
            replayLookup.Parameters.AddWithValue("@hash", Hash(token));
            var replayAccount = await replayLookup.ExecuteScalarAsync(ct) as string;
            if (!string.IsNullOrWhiteSpace(replayAccount))
            {
                await using var revokeFamily = new SqlCommand(
                    "UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId=@account AND RevokedAtUtc IS NULL", c, tx);
                revokeFamily.Parameters.AddWithValue("@account", replayAccount);
                await revokeFamily.ExecuteNonQueryAsync(ct);
                await tx.CommitAsync(ct);
            }
            else await tx.RollbackAsync(ct);
            return null;
        }

        var row = new RefreshSession(reader.GetGuid(0), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3), reader.IsDBNull(4) ? null : reader.GetString(4),
            reader.GetString(5), reader.GetString(6), reader.GetString(7), reader.GetString(8),
            reader.IsDBNull(9) ? null : reader.GetGuid(9), reader.GetString(10),
            reader.IsDBNull(11) ? null : new DateTimeOffset(DateTime.SpecifyKind(reader.GetDateTime(11), DateTimeKind.Utc), TimeSpan.Zero));
        await reader.DisposeAsync();
        if (!string.Equals(row.DeviceId, device, StringComparison.Ordinal))
        {
            await using var revokeFamily = new SqlCommand(
                "UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId=@account AND RevokedAtUtc IS NULL", c, tx);
            revokeFamily.Parameters.AddWithValue("@account", row.AccountId);
            await revokeFamily.ExecuteNonQueryAsync(ct);
            await tx.CommitAsync(ct);
            return null;
        }

        await using var update = new SqlCommand(
            "UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE SessionId=@id", c, tx);
        update.Parameters.AddWithValue("@id", row.SessionId);
        await update.ExecuteNonQueryAsync(ct);
        await tx.CommitAsync(ct);
        return row;
    }

    public async Task CompleteRotationAsync(RefreshSession old, string newToken, DateTimeOffset expires, CancellationToken ct)
    {
        const string sql = """
            INSERT dbo.MobileRefreshSessions
              (SessionId,AccountId,DeviceId,TokenHash,CreatedAtUtc,ExpiresAtUtc,BuildingId,ApartmentId,
               Role,SecurityStamp,Email,DisplayName,TenantId,PermissionsJson,MfaVerifiedAtUtc)
            VALUES (@id,@account,@device,@hash,SYSUTCDATETIME(),@expires,@building,@apartment,
                    @role,@stamp,@email,@name,@tenant,@permissions,@mfaVerifiedAt)
            """;
        await using var c = await OpenAsync(ct);
        await using var cmd = new SqlCommand(sql, c);
        cmd.Parameters.AddWithValue("@id", Guid.NewGuid());
        cmd.Parameters.AddWithValue("@account", old.AccountId);
        cmd.Parameters.AddWithValue("@device", old.DeviceId);
        cmd.Parameters.AddWithValue("@hash", Hash(newToken));
        cmd.Parameters.AddWithValue("@expires", expires.UtcDateTime);
        cmd.Parameters.AddWithValue("@building", old.BuildingId ?? string.Empty);
        cmd.Parameters.AddWithValue("@apartment", (object?)old.ApartmentId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@role", old.Role);
        cmd.Parameters.AddWithValue("@stamp", old.SecurityStamp);
        cmd.Parameters.AddWithValue("@email", old.Email);
        cmd.Parameters.AddWithValue("@name", old.DisplayName);
        cmd.Parameters.AddWithValue("@tenant", (object?)old.TenantId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("@permissions", old.PermissionsJson);
        cmd.Parameters.AddWithValue("@mfaVerifiedAt", (object?)old.MfaVerifiedAtUtc?.UtcDateTime ?? DBNull.Value);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RevokeAsync(string token, CancellationToken ct)
    {
        await using var c = await OpenAsync(ct);
        await using var cmd = new SqlCommand("UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE TokenHash=@hash AND RevokedAtUtc IS NULL", c);
        cmd.Parameters.AddWithValue("@hash", Hash(token));
        await cmd.ExecuteNonQueryAsync(ct);
    }

    public async Task RevokeAccountAsync(string account, CancellationToken ct)
    {
        await using var c = await OpenAsync(ct);
        await using var cmd = new SqlCommand("UPDATE dbo.MobileRefreshSessions SET RevokedAtUtc=SYSUTCDATETIME() WHERE AccountId=@account AND RevokedAtUtc IS NULL", c);
        cmd.Parameters.AddWithValue("@account", account);
        await cmd.ExecuteNonQueryAsync(ct);
    }

    private static byte[] Hash(string value) => SHA256.HashData(Encoding.UTF8.GetBytes(value));
}

public sealed record RefreshSession(Guid SessionId, string AccountId, string DeviceId, string? BuildingId,
    string? ApartmentId, string Role, string SecurityStamp, string Email, string DisplayName,
    Guid? TenantId, string PermissionsJson, DateTimeOffset? MfaVerifiedAtUtc)
{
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
