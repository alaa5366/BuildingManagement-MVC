using BuildingManagementMvc.Services;
using BuildingManagementMvc.Startup;
using Microsoft.Extensions.Options;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;
using Serilog;

QuestPDF.Settings.License = LicenseType.Community;
QuestPDF.Settings.UseEnvironmentFonts = false;

var builder = WebApplication.CreateBuilder(args);
var isSuperAdminBootstrapCommand = args.Contains("--bootstrap-superadmins", StringComparer.OrdinalIgnoreCase);

LoggingSetup.CreateBootstrapLogger();

try
{
    LoggingSetup.Configure(builder);

    // User secrets are already added by WebApplication.CreateBuilder in Development, below environment variables
    // and the command line. Do not add them again here: a second registration would rank them above both.

    var cookieSecurePolicy = builder.Environment.IsDevelopment()
        ? CookieSecurePolicy.SameAsRequest
        : CookieSecurePolicy.Always;

    HostingSetup.ConfigureRequestLimits(builder);
    HostingSetup.AddRateLimiting(builder);
    ObservabilitySetup.Configure(builder);
    ApplicationServices.AddMvc(builder);
    ApplicationServices.AddApplicationServices(builder);
    LocalizationSetup.Configure(builder);
    AuthenticationSetup.AddCookieAuthentication(builder, cookieSecurePolicy);
    AuthenticationSetup.AddSessionTempDataAndAntiforgery(builder, cookieSecurePolicy);
    HostingSetup.ConfigureForwardedHeaders(builder);

    // HSTS for production (PR10): one year and subdomains by default. Preload is opt-in:
    // enable Security:Hsts:Preload only after confirming every subdomain serves HTTPS.
    var hstsSection = builder.Configuration.GetSection("Security:Hsts");
    builder.Services.AddHsts(options =>
    {
        options.MaxAge = TimeSpan.FromDays(hstsSection.GetValue("MaxAgeDays", 365));
        options.IncludeSubDomains = hstsSection.GetValue("IncludeSubDomains", true);
        options.Preload = hstsSection.GetValue("Preload", false);
    });

    var encryptionSecret = DataProtectionSetup.Configure(builder, isSuperAdminBootstrapCommand);

    // Refresh the dynamic localization cache as part of host startup, not before
    // app.Run(). WebApplicationFactory must be able to intercept the built host first.
    if (!isSuperAdminBootstrapCommand)
        builder.Services.AddHostedService<LanguageRuntimeRefreshHostedService>();

    var app = builder.Build();

    if (app.Environment.IsDevelopment())
        DevelopmentDiagnostics.PrintConfigurationSources(app);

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
        await SuperAdminBootstrap.RunAsync(app);
        return;
    }

    SecretVerifier.AllowLegacyPlain = app.Configuration.GetValue<bool>("Auth:AllowLegacyPlainPins");

    // Versioned backup key ring (PR9): the active version is recorded on every new artifact
    // and retired secrets are kept only in the secret store so older archives stay readable.
    var backupKeyVersion = app.Configuration["Encryption:BackupKeyVersion"];
    var retiredBackupKeys = new Dictionary<string, string>(StringComparer.Ordinal);
    var retiredKeysSection = app.Configuration.GetSection("Encryption:RetiredBackupKeys");
    foreach (var child in retiredKeysSection.GetChildren())
    {
        if (!string.IsNullOrWhiteSpace(child.Value)) retiredBackupKeys[child.Key] = child.Value;
    }
    BackupFileProtector.Initialize(encryptionSecret!,
        string.IsNullOrWhiteSpace(backupKeyVersion) ? BackupFileProtector.DefaultKeyVersion : backupKeyVersion,
        retiredBackupKeys.Count > 0 ? retiredBackupKeys : null);

    // Startup must never rewrite credentials or create/clean operational tables.
    // Legacy PIN reconciliation is handled only by an explicit, checkpointed migration.
    // Login throttling currently uses bounded in-memory counters only; no startup SQL is executed.

    // ============================================================
    // Middleware
    // ============================================================
    app.UseForwardedHeaders();
    app.UseMiddleware<CorrelationIdMiddleware>();

    LoggingSetup.UseRequestLogging(app);

    app.UseMiddleware<SecurityHeadersMiddleware>();

    FontRegistration.Register(app);

    // Use the same safe exception page in Development and Production; never expose
    // framework exception details to an end user through the browser.
    app.UseExceptionHandler("/Home/Error");

    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
        app.UseHttpsRedirection();
    }

    // Android APK and iOS IPA files use non-default extensions; register their
    // MIME types so StaticFileMiddleware serves them instead of treating them
    // as unknown files. The .sha256 checksum files are served as plain text.
    var staticFileContentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
    staticFileContentTypes.Mappings[".apk"] = "application/vnd.android.package-archive";
    staticFileContentTypes.Mappings[".ipa"] = "application/octet-stream";
    staticFileContentTypes.Mappings[".sha256"] = "text/plain";
    app.UseStaticFiles(new StaticFileOptions
    {
        ContentTypeProvider = staticFileContentTypes
    });

    var locOptions = app.Services.GetRequiredService<IOptions<RequestLocalizationOptions>>();
    app.UseRequestLocalization(locOptions.Value);

    // Place status-code handling before endpoint routing so re-execution resolves
    // the shared error endpoint for both GET and form POST requests.
    app.UseWhen(
        context => !RequestClassifier.IsNonBrowserRequest(context.Request),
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

    // Local development APKs are intentionally not placed under wwwroot.
    // This endpoint is available only in Development and to loopback clients.
    app.MapGet("/__local/mobile/{fileName}", (HttpContext context, IWebHostEnvironment environment, string fileName) =>
    {
        if (!environment.IsDevelopment()
            || context.Connection.RemoteIpAddress is not { } remoteAddress
            || !System.Net.IPAddress.IsLoopback(remoteAddress))
        {
            return Results.NotFound();
        }

        var allowedBuilds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["BuildingManagement-latest.apk"] = Path.Combine("local-release", "BuildingManagement-latest.apk"),
            ["BuildingManagement-latest.ipa"] = Path.Combine("local-release", "BuildingManagement-latest.ipa"),
            ["BuildingManagement-Android-arm64-Release.apk"] = Path.Combine("release-4a9f359", "BuildingManagement-Android-arm64-Release.apk"),
            ["BuildingManagement.Mobile.Debug.apk"] = "BuildingManagement.Mobile.Debug.apk"
        };

        if (!allowedBuilds.TryGetValue(fileName, out var relativePath))
            return Results.NotFound();

        var buildPath = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "artifacts", "mobile", relativePath));
        var mobileRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "artifacts", "mobile")) + Path.DirectorySeparatorChar;
        if (!buildPath.StartsWith(mobileRoot, StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(buildPath))
            return Results.NotFound();

        var contentType = Path.GetExtension(fileName).Equals(".ipa", StringComparison.OrdinalIgnoreCase)
            ? "application/octet-stream"
            : "application/vnd.android.package-archive";
        return Results.File(buildPath, contentType, fileName);
    });

    app.Run();
}
catch (Microsoft.Extensions.Hosting.HostAbortedException)
{
    // WebApplicationFactory and EF Core design-time tooling use this exception
    // to intercept the built host. It must propagate; swallowing it prevents
    // the test host and EF tooling from observing the application host.
    throw;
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

/// <summary>Entry point marker used by the integration tests (<c>WebApplicationFactory&lt;Program&gt;</c>).</summary>
public partial class Program { }
