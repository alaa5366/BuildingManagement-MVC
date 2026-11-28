using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var appDb = builder.Configuration.GetConnectionString("Default")
    ?? builder.Configuration.GetConnectionString("BuildingManagement");
var encryptionSecret = builder.Configuration["Encryption:SecretKey"];
if (string.IsNullOrWhiteSpace(appDb))
    throw new InvalidOperationException("ConnectionStrings:BuildingManagement must be configured outside source control.");
if (string.IsNullOrWhiteSpace(encryptionSecret))
    throw new InvalidOperationException("Encryption:SecretKey must match the existing BuildingManagement encryption key and must be stored as a secret.");

builder.Services.AddDbContextFactory<AppDbContext>(options =>
    options.UseSqlServer(appDb, sql => sql.EnableRetryOnFailure(3)));
builder.Services.AddSingleton<IPasswordHasher, BcryptPasswordHasher>();
builder.Services.AddScoped<IdentityAccountAuthenticationService>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddSingleton<BuildingSqlStore>();
builder.Services.AddSingleton<BuildingsService>();
builder.Services.AddSingleton<IAuditLogger, AuditLogger>();
builder.Services.AddSingleton<LanguageAdministrationService>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<TwoFactorService>();
builder.Services.AddSingleton<IEncryptionService, AesEncryptionService>();
builder.Services.AddMemoryCache();
builder.Services.AddHealthChecks();

var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
if (string.IsNullOrWhiteSpace(dataProtectionKeysPath))
{
    dataProtectionKeysPath = builder.Environment.IsDevelopment()
        ? Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "..", "keys"))
        : Path.GetFullPath(Path.Combine(builder.Environment.ContentRootPath, "..", "private", "BuildingManagement", "DataProtection-Keys"));
}
Directory.CreateDirectory(dataProtectionKeysPath);
var dataProtectionKeyHolder = new DataProtectionKeyHolder(encryptionSecret);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
    .SetApplicationName("BuildingManagement");
builder.Services.Configure<KeyManagementOptions>(options =>
    options.XmlEncryptor = new AesGcmXmlEncryptor(dataProtectionKeyHolder.Key));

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

builder.Services.AddMobileApi(builder.Configuration, builder.Environment);
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    var origins = builder.Configuration.GetSection("MobileApi:CorsOrigins").Get<string[]>() ?? [];
    if (origins.Length > 0)
        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));

var app = builder.Build();
await app.Services.GetRequiredService<LanguageAdministrationService>().RefreshRuntimeAsync();
app.UseExceptionHandler();
if (!app.Environment.IsDevelopment()) app.UseHttpsRedirection();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapHealthChecks("/health/live");
app.MapMobileApi(builder.Configuration, app.Environment);
app.Run();
