using Microsoft.AspNetCore.Mvc;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Authentication.Cookies;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;
using System.Globalization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Authentication;
using System.Security.Claims;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Serilog;
using Serilog.Events;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Net;

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.UseEnvironmentFonts = false;

static bool IsNonBrowserRequest(HttpRequest request) =>
    request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase) ||
    string.Equals(request.Headers["X-Requested-With"].ToString(), "XMLHttpRequest", StringComparison.OrdinalIgnoreCase) ||
    (request.Headers["Accept"].ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase) &&
     !request.Headers["Accept"].ToString().Contains("text/html", StringComparison.OrdinalIgnoreCase));

var builder = WebApplication.CreateBuilder(args);
var isSuperAdminBootstrapCommand = args.Contains("--bootstrap-superadmins", StringComparer.OrdinalIgnoreCase);

// ═══════════════════════════════════════════════════════════════
// ✅ Serilog — bootstrap logger (يلتقط أخطاء الإقلاع)
// ═══════════════════════════════════════════════════════════════
Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    // ═══════════════════════════════════════════════════════════════
    // ✅ Serilog — التكامل مع ASP.NET Core (structured logging)
    // ═══════════════════════════════════════════════════════════════
    builder.Host.UseSerilog((ctx, services, cfg) =>
    {
        cfg.ReadFrom.Configuration(ctx.Configuration)
           .ReadFrom.Services(services)
           .Enrich.FromLogContext();

        // ✅ logs/serilog/ داخل ContentRoot
        // التطوير: D:\projects\BuildingManagement-MVC\logs\serilog
        // الإنتاج (MonsterASP): D:\home\site\wwwroot\logs\serilog
        // (محمي بـ web.config: hiddenSegments)
        var logsDir = Path.Combine(ctx.HostingEnvironment.ContentRootPath, "logs", "serilog");
        Directory.CreateDirectory(logsDir);

        cfg.WriteTo.File(
            path: Path.Combine(logsDir, "serilog-.txt"),
            rollingInterval: RollingInterval.Day,
            retainedFileCountLimit: 14,
            rollOnFileSizeLimit: true,
            fileSizeLimitBytes: 10 * 1024 * 1024, // 10 MB/ملف
            shared: true,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}");
    });

    if (builder.Environment.IsDevelopment())
    {
        builder.Configuration.AddUserSecrets<Program>(optional: true);
    }

    var cookieSecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    builder.Services.Configure<FormOptions>(options =>
    {
        options.ValueCountLimit = 10000;
        options.KeyLengthLimit = 4096;
        options.ValueLengthLimit = 4 * 1024 * 1024;
        options.MultipartBodyLengthLimit = 10 * 1024 * 1024;
        options.MultipartHeadersCountLimit = 32;
        options.MultipartHeadersLengthLimit = 32 * 1024;
    });

    builder.WebHost.ConfigureKestrel(options =>
    {
        options.Limits.MaxRequestHeadersTotalSize = 64 * 1024;
        options.Limits.MaxRequestLineSize = 16 * 1024;
        options.Limits.MaxRequestBodySize = 5 * 1024 * 1024;
        options.Limits.MaxRequestBufferSize = 4 * 1024 * 1024;
    });

    builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = 5 * 1024 * 1024);

    builder.Services.AddRateLimiter(o =>
    {
        o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        o.AddPolicy("lookup", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 120,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        o.AddPolicy("login", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 30,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0
                }));
        o.AddPolicy("mobile-login", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    AutoReplenishment = true,
                    PermitLimit = 8,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                }));
        o.AddPolicy("mobile-refresh", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    AutoReplenishment = true,
                    PermitLimit = 20,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                }));
        o.AddPolicy("demo-request", httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 5,
                    Window = TimeSpan.FromMinutes(15),
                    QueueLimit = 0
                }));
    });

    builder.Services.AddControllersWithViews(options =>
    {
        options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
        options.Filters.Add(new BuildingManagementMvc.Services.BuildingWriteLockFilter());
    })
        .AddViewLocalization()
        .AddDataAnnotationsLocalization(options =>
        {
            options.DataAnnotationLocalizerProvider = (type, factory) =>
                new BuildingManagementMvc.Services.LocStringLocalizer();
        });

    var sqlConn = builder.Configuration.GetConnectionString("Default");
    if (string.IsNullOrWhiteSpace(sqlConn))
        throw new InvalidOperationException("ConnectionStrings:Default مطلوب.");

    builder.Services.AddDbContextFactory<AppDbContext>(o =>
        o.UseSqlServer(sqlConn, sqlOptions =>
            sqlOptions.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));

    builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
    builder.Services.AddSingleton<IAuthorizationPermissionCatalog, DefaultAuthorizationPermissionCatalog>();
    builder.Services.AddScoped<AuthorizationEvaluator>();
    builder.Services.AddScoped<ApartmentOwnershipService>();
    builder.Services.AddScoped<ApartmentAccessGrantService>();
    builder.Services.AddScoped<LegacyIdentityMappingService>();
    builder.Services.AddScoped<LedgerPostingService>();
builder.Services.AddScoped<TargetWalletReadService>();
builder.Services.AddScoped<TargetWalletAdjustmentWorkflowService>();
builder.Services.AddScoped<TargetDepositWorkflowService>();
builder.Services.AddScoped<TargetExpenseRevenueWorkflowService>();
builder.Services.AddScoped<TargetFinanceReadService>();
builder.Services.AddScoped<TargetAccountIdentityResolver>();
builder.Services.AddScoped<TargetPollsService>();
builder.Services.AddScoped<TargetMaintenanceService>();
builder.Services.AddScoped<TargetWhatsAppService>();
builder.Services.AddScoped<TargetQrService>();

    // ✅ Health Checks (فحص صحة الداتابيز)
    builder.Services.AddHealthChecks()
        .AddDbContextCheck<AppDbContext>("Database", tags: new[] { "ready" });

    Log.Information("Storage provider configured: {StorageProvider}", "Sql");

    builder.Services.AddSingleton<BuildingSqlStore>();

    builder.Services.AddSingleton<BuildingsService>();
    builder.Services.AddSingleton<WalletService>();
    builder.Services.AddSingleton<ExpensesService>();
    builder.Services.AddSingleton<RevenuesService>();
    builder.Services.AddSingleton<AuditLogService>();
    builder.Services.AddScoped<ReportsService>();
    builder.Services.AddScoped<InvoiceService>();
    builder.Services.AddSingleton<InvoicePdfService>();
    builder.Services.AddSingleton<OcrService>();
    builder.Services.AddSingleton<TransactionParser>();
    builder.Services.AddSingleton<CloudinaryService>();
    builder.Services.AddScoped<WalletReceiptAccessService>();
    builder.Services.AddSingleton<ExcelTemplateService>();
    builder.Services.AddSingleton<ExcelImportService>();
    builder.Services.AddSingleton<QrSecurityService>();
    builder.Services.AddSingleton<MobileStreamTokenService>();
    builder.Services.AddSingleton<QrAuthService>();
    builder.Services.AddSingleton<LoginThrottle>();
    builder.Services.AddSingleton<TwoFactorService>();
    builder.Services.AddSingleton<SessionRevalidator>();
    builder.Services.AddSingleton<QrCodePdfService>();
    builder.Services.AddSingleton<QrGeneratorService>();
    builder.Services.AddSingleton<QrTokenStoreService>();
    builder.Services.AddScoped<TargetNotificationsService>();
    builder.Services.AddScoped<ImpersonationService>();

    builder.Services.AddScoped<SettingsService>();
    builder.Services.AddSingleton<LanguageAdministrationService>();

    builder.Services.AddSingleton<PresenceService>();
    builder.Services.AddScoped<BuildingMapService>();

    builder.Services.AddScoped<BackupService>();
    builder.Services.AddScoped<ScheduledBackupService>();
    builder.Services.AddHostedService<BackupScheduler>();
builder.Services.AddHostedService<TenantSubscriptionLifecycleService>();

    builder.Services.AddScoped<AuditLogQueryService>();
    builder.Services.AddScoped<ApplicationLogQueryService>();
    builder.Services.AddScoped<CategoriesService>();

    builder.Services.AddSingleton<IAuditLogger, AuditLogger>();
    builder.Services.AddSingleton<AuditLogger>();
    builder.Services.AddScoped<AdminManagementService>();
    builder.Services.AddScoped<PersonPhoneCorrectionService>();
    builder.Services.AddScoped<ResidentAccountProvisioningService>();
    builder.Services.AddScoped<AccountManagementService>();
    builder.Services.AddScoped<IdentityGovernanceService>();

    builder.Services.AddSingleton<IEncryptionService, AesEncryptionService>();
    builder.Services.AddSingleton<DvrService>();
    builder.Services.AddHttpClient<MediaMtxService>();

    builder.Services.AddDistributedMemoryCache();

    builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
    builder.Services.AddScoped<IdentityAccountAuthenticationService>();
    builder.Services.AddScoped<TenantProvisioningService>();
    builder.Services.AddScoped<TenantSubscriptionAdministrationService>();
    builder.Services.AddScoped<TenantBillingService>();
    builder.Services.AddScoped<TenantMembershipManagementService>();
builder.Services.AddScoped<TenantFeatureEntitlementService>();
    builder.Services.AddScoped<TenantPlatformStatusService>();
builder.Services.AddSingleton<TenantSubscriptionAccessService>();
    builder.Services.AddSingleton<ResidentsService>();

    builder.Services.AddSession(options =>
    {
        options.IdleTimeout = TimeSpan.FromMinutes(30);
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.Name = "bm_session";
        options.Cookie.SecurePolicy = cookieSecurePolicy;
    });

    builder.Services.AddMemoryCache();
    builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

    builder.Services.Configure<RequestLocalizationOptions>(options =>
    {
        // Enabled languages are selected from the database; register valid .NET cultures so adding a language does not require redeployment.
        var supportedCultures = CultureInfo.GetCultures(CultureTypes.AllCultures)
            .Where(c => !string.IsNullOrWhiteSpace(c.Name))
            .DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        options.DefaultRequestCulture = new RequestCulture(LanguageAdministrationService.GetDefaultCulture());
        options.SupportedCultures = supportedCultures;
        options.SupportedUICultures = supportedCultures;

        options.RequestCultureProviders.Clear();
        options.RequestCultureProviders.Add(new CustomRequestCultureProvider(context =>
        {
            var cookie = context.Request.Cookies[CookieRequestCultureProvider.DefaultCookieName];
            var culture = LanguageAdministrationService.ResolveEnabledRequestCulture(cookie);
            return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(culture));
        }));

        // The database-backed language cache is refreshed before middleware starts,
        // so both the default and cookie validation use the current enabled catalog.
    });

    builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
        .AddCookie(options =>
        {
            options.LoginPath = "/Account/LoginChoice";
            options.AccessDeniedPath = "/Home/AccessDenied";
            options.ExpireTimeSpan = TimeSpan.FromDays(7);
            options.SlidingExpiration = true;
            options.Cookie.Name = "bm_auth";
            options.Cookie.HttpOnly = true;
            options.Cookie.SecurePolicy = cookieSecurePolicy;
            options.Cookie.SameSite = SameSiteMode.Lax;

            options.Events = new CookieAuthenticationEvents
            {
                OnRedirectToLogin = async ctx =>
                {
                    if (IsNonBrowserRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        ctx.Response.ContentType = "application/problem+json";
                        await ctx.Response.WriteAsJsonAsync(new
                        {
                            type = "about:blank",
                            title = "Authentication required",
                            status = StatusCodes.Status401Unauthorized,
                            traceId = ctx.HttpContext.TraceIdentifier
                        });
                        return;
                    }

                    ctx.Response.Redirect(ctx.RedirectUri);
                },
                OnRedirectToAccessDenied = async ctx =>
                {
                    if (IsNonBrowserRequest(ctx.Request))
                    {
                        ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
                        ctx.Response.ContentType = "application/problem+json";
                        await ctx.Response.WriteAsJsonAsync(new
                        {
                            type = "about:blank",
                            title = "Access denied",
                            status = StatusCodes.Status403Forbidden,
                            traceId = ctx.HttpContext.TraceIdentifier
                        });
                        return;
                    }

                    var reason = ctx.HttpContext.Items["AccessDeniedReason"]?.ToString() ?? "PermissionDenied";
                    var target = Microsoft.AspNetCore.Http.Extensions.UriHelper.BuildRelative(
                        ctx.Request.PathBase,
                        options.AccessDeniedPath,
                        Microsoft.AspNetCore.Http.QueryString.Create("reason", reason));
                    ctx.Response.Redirect(target);
                },
                OnValidatePrincipal = async ctx =>
                {
                    var revalidator = ctx.HttpContext.RequestServices.GetRequiredService<SessionRevalidator>();

                    SessionRevalidator.Result result;
                    try
                    {
                        result = await revalidator.ValidateAsync(ctx.Principal!);
                    }
                    catch (Exception ex)
                    {
                        var logger = ctx.HttpContext.RequestServices.GetRequiredService<ILogger<Program>>();
                        logger.LogError(ex, "[SessionRevalidator] Failed to validate principal; rejecting the session");
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return;
                    }

                    if (!result.Valid)
                    {
                        ctx.RejectPrincipal();
                        await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        return;
                    }

                    if (result.Permissions != null)
                    {
                        var current = ctx.Principal!.FindAll("perm").Select(c => c.Value).OrderBy(x => x);
                        var fresh = result.Permissions.Distinct().OrderBy(x => x);

                        if (!current.SequenceEqual(fresh))
                        {
                            var old = ctx.Principal!.Identities.First();
                            var updated = new ClaimsIdentity(
                                old.Claims.Where(c => c.Type != "perm"),
                                old.AuthenticationType, old.NameClaimType, old.RoleClaimType);

                            foreach (var p in fresh)
                                updated.AddClaim(new Claim("perm", p));

                            ctx.ReplacePrincipal(new ClaimsPrincipal(updated));
                            ctx.ShouldRenew = true;
                        }
                    }
                }
            };
        });

    builder.Services.AddAuthorization();

    builder.Services.Configure<Microsoft.AspNetCore.Mvc.CookieTempDataProviderOptions>(options =>
    {
        options.Cookie.Name = "bm_tempdata";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });

    builder.Services.AddAntiforgery(options =>
    {
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = cookieSecurePolicy;
        options.Cookie.SameSite = SameSiteMode.Lax;
    });

    var knownProxies = (builder.Configuration["Proxy:KnownProxies"] ?? "")
        .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.KnownIPNetworks.Clear();
        options.KnownProxies.Clear();

        if (knownProxies.Length > 0)
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                                     | ForwardedHeaders.XForwardedProto
                                     | ForwardedHeaders.XForwardedHost;
            foreach (var p in knownProxies)
                if (System.Net.IPAddress.TryParse(p, out var ip)) options.KnownProxies.Add(ip);
        }
        else
        {
            options.ForwardedHeaders = ForwardedHeaders.XForwardedProto;
        }
    });

    string? encryptionSecret = null;
    if (!isSuperAdminBootstrapCommand)
    {
        var dpKeysPath = builder.Configuration["DataProtection:KeysPath"];
        if (string.IsNullOrWhiteSpace(dpKeysPath))
        {
            dpKeysPath = builder.Environment.IsDevelopment()
                ? Path.Combine(builder.Environment.ContentRootPath, "keys")
                : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "private",
                    "BuildingManagement", "DataProtection-Keys"));
        }
        Directory.CreateDirectory(dpKeysPath);

        builder.Services.AddDataProtection()
            .PersistKeysToFileSystem(new DirectoryInfo(dpKeysPath))
            .SetApplicationName("BuildingManagement");

        encryptionSecret = ConfigSecrets.Require(builder.Configuration, "Encryption:SecretKey");
        var dpKeyHolder = new DataProtectionKeyHolder(encryptionSecret);
        builder.Services.AddSingleton(dpKeyHolder);
        builder.Services.Configure<KeyManagementOptions>(o => o.XmlEncryptor = new AesGcmXmlEncryptor(dpKeyHolder.Key));
        builder.Services.AddMobileApi(builder.Configuration, builder.Environment);
    }

    var app = builder.Build();
    if (!isSuperAdminBootstrapCommand)
        await app.Services.GetRequiredService<LanguageAdministrationService>().RefreshRuntimeAsync();

    if (app.Environment.IsDevelopment())
    {
        Console.WriteLine("=== Configuration Sources ===");
        if (app.Configuration is IConfigurationRoot root)
        {
            foreach (var source in root.Providers)
                Console.WriteLine($"  - {source}");
        }
        var _pidclo = app.Configuration["Cloudinary:CloudName"];
        var _keycol = app.Configuration["Cloudinary:ApiKey"];
        var _pthcol = app.Configuration["Cloudinary:ApiSecret"];
        var _xl = app.Configuration["Excel:SecretKey"];
        var _qr = app.Configuration["Qr:SecretKey"];
        var _enc = app.Configuration["Encryption:SecretKey"];
        var _adm = app.Configuration["Auth:SuperAdminEmails"];
        Console.WriteLine("==============================");
        Console.WriteLine($"  Cloudinary:CloudName            = {_pidclo ?? "NULL"}");
        Console.WriteLine($"  Cloudinary:ApiKey               = {(_keycol != null ? $"loaded ({_keycol.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Cloudinary:ApiSecret            = {(_pthcol != null ? $"loaded ({_pthcol.Length} chars)" : "NULL")}");
        Console.WriteLine("==============================");
        Console.WriteLine($"  Excel:SecretKey                 = {(_xl != null ? $"loaded ({_xl.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Qr:SecretKey                    = {(_qr != null ? $"loaded ({_qr.Length} chars)" : "NULL")}");
        Console.WriteLine($"  Encryption:SecretKey            = {(_enc != null ? $"loaded ({_enc.Length} chars)" : "NULL")}");
        Console.WriteLine("==============================");
        Console.WriteLine($"  Auth:SuperAdminEmails           = {(_adm != null ? "loaded" : "NULL")}");
        Console.WriteLine("==============================");
    }

    if (!isSuperAdminBootstrapCommand)
    {
        ConfigSecrets.Require(app.Configuration, "Cloudinary:CloudName");
        ConfigSecrets.Require(app.Configuration, "Cloudinary:ApiKey");
        ConfigSecrets.Require(app.Configuration, "Cloudinary:ApiSecret");
        ConfigSecrets.Require(app.Configuration, "Excel:SecretKey");
        ConfigSecrets.Require(app.Configuration, "Qr:SecretKey");
        ConfigSecrets.Require(app.Configuration, "Encryption:SecretKey");
    }

    var superAdminEmails = ConfigSecrets.Require(app.Configuration, "Auth:SuperAdminEmails");
    SuperAdminIdentityPolicy.Configure(superAdminEmails);

    // Explicit one-time command: bootstrap only the two pre-existing allow-listed
    // target identity accounts. Passwords are supplied through process environment
    // variables and are never written to configuration, logs, or source control.
    if (isSuperAdminBootstrapCommand)
    {
        var connectionBuilder = new System.Data.Common.DbConnectionStringBuilder
        {
            ConnectionString = ConfigSecrets.Require(app.Configuration, "ConnectionStrings:Default")
        };
        var databaseName = connectionBuilder.TryGetValue("Initial Catalog", out var initialCatalog)
            ? Convert.ToString(initialCatalog, CultureInfo.InvariantCulture)
            : connectionBuilder.TryGetValue("Database", out var database)
                ? Convert.ToString(database, CultureInfo.InvariantCulture)
                : null;
        if (!string.Equals(databaseName, "BuildingManagement_RestoreTest", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "SuperAdmin bootstrap is restricted to the BuildingManagement_RestoreTest database.");

        var hotmailPassword = Environment.GetEnvironmentVariable("BM_SUPERADMIN_HOTMAIL_PASSWORD");
        var gmailPassword = Environment.GetEnvironmentVariable("BM_SUPERADMIN_GMAIL_PASSWORD");
        if (string.IsNullOrWhiteSpace(hotmailPassword) || hotmailPassword.Length < 14 ||
            string.IsNullOrWhiteSpace(gmailPassword) || gmailPassword.Length < 14)
            throw new InvalidOperationException(
                "Both BM_SUPERADMIN_HOTMAIL_PASSWORD and BM_SUPERADMIN_GMAIL_PASSWORD must be supplied (minimum 14 characters).");

        using var bootstrapScope = app.Services.CreateScope();
        var identityAuth = bootstrapScope.ServiceProvider.GetRequiredService<IdentityAccountAuthenticationService>();
        var hotmailCreated = await identityAuth.BootstrapSuperAdminAsync("alaa5366@hotmail.com", hotmailPassword);
        var gmailCreated = await identityAuth.BootstrapSuperAdminAsync("alaa5366@gmail.com", gmailPassword);

        Console.WriteLine($"Hotmail SuperAdmin bootstrap: {(hotmailCreated ? "created" : "not changed — verify account/role/credential state")}");
        Console.WriteLine($"Gmail SuperAdmin bootstrap: {(gmailCreated ? "created" : "not changed — verify account/role/credential state")}");
        if (!hotmailCreated || !gmailCreated)
            throw new InvalidOperationException("One or more SuperAdmin accounts were not bootstrapped. Review the account state before retrying.");
        return;
    }

    SecretVerifier.AllowLegacyPlain = app.Configuration.GetValue<bool>("Auth:AllowLegacyPlainPins");

    BackupFileProtector.Initialize(encryptionSecret!);

    // Startup must never rewrite credentials or create/clean operational tables.
    // Legacy PIN reconciliation is handled only by an explicit, checkpointed migration.
    // Login throttling currently uses bounded in-memory counters only; no startup SQL is executed.

    // ============================================================
    // Middleware
    // ============================================================
    app.UseForwardedHeaders();
    app.UseMiddleware<CorrelationIdMiddleware>();

    // ✅ Serilog request logging (بعد ForwardedHeaders، قبل الاستثناءات)
    app.UseSerilogRequestLogging(options =>
    {
        options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
        options.GetLevel = (httpContext, elapsed, ex) =>
        {
            if (ex != null || httpContext.Response.StatusCode >= 500) return LogEventLevel.Error;
            if (httpContext.Response.StatusCode >= 400) return LogEventLevel.Warning;
            return LogEventLevel.Information;
        };
        options.EnrichDiagnosticContext = (diag, ctx) =>
        {
            diag.Set("CorrelationId", ctx.TraceIdentifier);
            diag.Set("RequestHost", ctx.Request.Host.Value ?? "");
            diag.Set("RequestScheme", ctx.Request.Scheme);
            diag.Set("RemoteIp", ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown");
            diag.Set("UserAgent", ctx.Request.Headers.UserAgent.ToString());
        };
    });

    var cspMode = (app.Configuration["Security:CspMode"] ?? "enforce").Trim().ToLowerInvariant();
    app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "SAMEORIGIN";
        h["Referrer-Policy"] = "strict-origin-when-cross-origin";
        h["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
        h["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
        h["X-Permitted-Cross-Domain-Policies"] = "none";
        if (ctx.Request.Path.StartsWithSegments("/Account") || ctx.Request.Path.StartsWithSegments("/QrImage"))
        {
            ctx.Response.OnStarting(() =>
            {
                if (!ctx.Response.Headers.ContainsKey("Cache-Control"))
                    ctx.Response.Headers["Cache-Control"] = "no-store";
                return Task.CompletedTask;
            });
        }

        // Razor pages are buffered so each response can receive a fresh nonce and
        // hashes for the exact legacy event-handler bodies rendered in that page.
        // This removes unsafe-inline without breaking existing MVC interactions.
        var htmlNavigation = ctx.Request.Headers["Accept"].Any(value =>
            value?.Contains("text/html", StringComparison.OrdinalIgnoreCase) == true);
        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        var hashes = new HashSet<string>(StringComparer.Ordinal);
        var cspHeader = cspMode == "report-only" ? "Content-Security-Policy-Report-Only" : "Content-Security-Policy";
        if (!htmlNavigation && cspMode != "off")
            h[cspHeader] = BuildCspPolicy(nonce, hashes);
        var originalBody = ctx.Response.Body;
        await using var buffer = htmlNavigation ? new MemoryStream() : null;
        if (buffer is not null) ctx.Response.Body = buffer;
        try
        {
            await next();
            if (cspMode != "off" && buffer is not null)
            {
                if (ctx.Response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true)
                {
                    buffer.Position = 0;
                    using var reader = new StreamReader(buffer, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true);
                    var html = await reader.ReadToEndAsync(ctx.RequestAborted);
                    html = Regex.Replace(html,
                        "<script\\b(?![^>]*\\bsrc\\s*=)(?![^>]*\\bnonce\\s*=)([^>]*)>",
                        match => "<script nonce=\"" + nonce + "\"" + match.Groups[1].Value + ">",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    foreach (Match handler in Regex.Matches(html,
                        "\\son[a-z][a-z0-9_-]*\\s*=\\s*(?:\\\"(?<double>[^\\\"]*)\\\"|'(?<single>[^']*)')",
                        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    {
                        var value = WebUtility.HtmlDecode(handler.Groups["double"].Success
                            ? handler.Groups["double"].Value : handler.Groups["single"].Value).Trim();
                        if (value.Length == 0) continue;
                        var digest = Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
                        hashes.Add("'sha256-" + digest + "'");
                    }
                    var htmlBytes = Encoding.UTF8.GetBytes(html);
                    ctx.Response.ContentLength = htmlBytes.Length;
                    h[cspHeader] = BuildCspPolicy(nonce, hashes);
                    ctx.Response.Body = originalBody;
                    await originalBody.WriteAsync(htmlBytes, ctx.RequestAborted);
                }
                else
                {
                    h[cspHeader] = BuildCspPolicy(nonce, hashes);
                    ctx.Response.Body = originalBody;
                    buffer.Position = 0;
                    await buffer.CopyToAsync(originalBody, ctx.RequestAborted);
                }
            }
            else if (buffer is not null)
            {
                ctx.Response.Body = originalBody;
                buffer.Position = 0;
                await buffer.CopyToAsync(originalBody, ctx.RequestAborted);
            }
        }
        finally
        {
            ctx.Response.Body = originalBody;
        }
    });

    static string BuildCspPolicy(string nonce, IEnumerable<string> eventHashes)
    {
        var hashSources = string.Join(" ", eventHashes);
        return "default-src 'self'; " +
            $"script-src 'self' 'nonce-{nonce}' 'unsafe-hashes' {hashSources}; " +
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
            "font-src 'self' data: https://fonts.gstatic.com; " +
            "img-src 'self' data: blob: https:; " +
            "media-src 'self' blob:; " +
            "connect-src 'self'; " +
            "frame-src 'self'; " +
            "worker-src 'self' blob:; " +
            "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";
    }

    var fontsDir = Path.Combine(app.Environment.WebRootPath, "fonts");

    if (Directory.Exists(fontsDir))
    {
        var fontFiles = Directory.GetFiles(fontsDir, "*.ttf");
        foreach (var fontFile in fontFiles)
        {
            try
            {
                using var stream = File.OpenRead(fontFile);
                FontManager.RegisterFont(stream);
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Failed to register font {FontFile}", Path.GetFileName(fontFile));
            }
        }
    }
    else
    {
        Log.Warning("Fonts directory was not found at {FontsDirectory}", fontsDir);
    }

    // Use the same safe exception page in Development and Production; never expose
    // framework exception details to an end user through the browser.
    app.UseExceptionHandler("/Home/Error");

    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    // Android APK files use a non-default extension; register the official MIME type
    // so StaticFileMiddleware serves them instead of treating them as unknown files.
    var staticFileContentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    staticFileContentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
    app.UseStaticFiles(new StaticFileOptions
    {
        ContentTypeProvider = staticFileContentTypes
    });

    var locOptions = app.Services.GetRequiredService<IOptions<RequestLocalizationOptions>>();
    app.UseRequestLocalization(locOptions.Value);

    // Place status-code handling before endpoint routing so re-execution resolves
    // the shared error endpoint for both GET and form POST requests.
    app.UseWhen(
        context => !IsNonBrowserRequest(context.Request),
        branch => branch.UseStatusCodePagesWithReExecute("/Home/StatusCode/{0}"));

    app.UseRouting();

    app.UseRateLimiter();

    app.UseSession();
    app.UseAuthentication();
    app.UseMiddleware<TenantSubscriptionReadOnlyMiddleware>();
    app.UseAuthorization();

    // Liveness checks only that the process can serve requests; readiness checks SQL.
    var readinessHealthOptions = new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = check => check.Tags.Contains("ready"),
        ResponseWriter = HealthCheckResponseWriter.WriteAsync
    };
    app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
    {
        Predicate = _ => false,
        ResponseWriter = HealthCheckResponseWriter.WriteAsync
    });
    app.MapHealthChecks("/health/ready", readinessHealthOptions);
    // Backward-compatible endpoint: /health continues to mean readiness.
    app.MapHealthChecks("/health", readinessHealthOptions);

    app.MapMobileApi(builder.Configuration, builder.Environment);

    app.MapControllerRoute(
        name: "default",
        pattern: "{controller=Home}/{action=Index}/{id?}");

    app.Run();
}
catch (Microsoft.Extensions.Hosting.HostAbortedException)
{
    // EF Core design-time tooling intentionally aborts the host after resolving
    // the application service provider. This is not an application startup failure.
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
    // Keep fatal startup details visible for explicit command-line maintenance operations,
    // even when the configured Serilog sink is unavailable or buffers output.
    Console.Error.WriteLine("FATAL: Application terminated unexpectedly.");
    Console.Error.WriteLine(ex.ToString());
    Environment.ExitCode = 1;
}
finally
{
    Log.CloseAndFlush();
}
