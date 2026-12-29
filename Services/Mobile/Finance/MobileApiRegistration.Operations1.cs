using System.Globalization;
using System.Security.Claims;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

/// <summary>Maps mobile platform operations for health, logs, presence, DVRs and supporting catalogs.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileOperationsEndpoints24(IEndpointRouteBuilder endpoints)
    {
        // ---------- System health ----------

endpoints.MapGet("/api/v1/mobile/system/health", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckService healthChecks,
    TimeProvider timeProvider, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, "system.health.view", ct))
        return Results.Forbid();

    var report = await healthChecks.CheckHealthAsync(cancellationToken: ct);
    using var process = System.Diagnostics.Process.GetCurrentProcess();
    var startedAtUtc = process.StartTime.ToUniversalTime();
    var uptime = (timeProvider.GetUtcNow().UtcDateTime - startedAtUtc).ToString("c", CultureInfo.InvariantCulture);
    var database = report.Entries.TryGetValue("Database", out var databaseCheck)
        ? databaseCheck.Status.ToString()
        : "غير محدد";
    var version = typeof(MobileApiRegistration).Assembly.GetName().Version?.ToString() ?? "غير محدد";
    var lastCheck = timeProvider.GetUtcNow().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

    return Results.Ok(new MobileHealthPageResponse(new MobileHealthDto(
        report.Status.ToString(), version, uptime, database, lastCheck)));
}).RequireAuthorization("MobileBearer");

// ---------- Application logs (sanitized, paged) ----------

endpoints.MapGet("/api/v1/mobile/logs", async (
    int? page, int? pageSize, string? level, string? search, string? source, bool? hasException,
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] ApplicationLogQueryService logs, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, "system.logs.view", ct))
        return Results.Forbid();

    var query = new ApplicationLogQuery
    {
        Page = Math.Clamp(page ?? 1, 1, 100),
        PageSize = Math.Clamp(pageSize ?? 50, 10, 100),
        Level = string.IsNullOrWhiteSpace(level) ? null : level.Trim(),
        Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
        Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
        HasException = hasException
    };
    var result = await logs.QueryPageAsync(query, ct);
    var entries = result.Items.Select((item, index) => new MobileLogEntryDto(
        string.IsNullOrWhiteSpace(item.CorrelationId)
            ? $"{item.Timestamp.UtcDateTime.Ticks}-{index}"
            : item.CorrelationId,
        item.Level, item.Message, item.SourceContext, item.Timestamp.UtcDateTime)).ToArray();
    return Results.Ok(new MobileLogsPageResponse(entries, result.TotalItems, result.CurrentPage, result.PageSize));
}).RequireAuthorization("MobileBearer");

// ---------- Presence (real) ----------

endpoints.MapGet("/api/v1/mobile/presence", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] PresenceService presence, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var byBuilding = await presence.GetByBuildingAsync(buildingId);
    var dtos = byBuilding.Select(kvp => new MobilePresenceDto(
        kvp.Key, kvp.Key, PresenceService.IsOnline(kvp.Value), kvp.Value.LastSeen
    )).ToList();
    return Results.Ok(new MobilePresencePageResponse(dtos));
}).RequireAuthorization("MobileBearer");

// ---------- DVR (real) ----------

endpoints.MapGet("/api/v1/mobile/dvrs", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] DvrService dvrs, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var devices = await dvrs.GetByBuildingAsync(buildingId);
    var dtos = devices.Select(d => new MobileDvrDto(
        d.Id, d.Name, d.IpAddress, d.IsActive ? "متصل" : "غير متصل", d.IsActive
    )).ToList();
    return Results.Ok(new MobileDvrsPageResponse(dtos));
}).RequireAuthorization("MobileBearer");

// ---------- Help (static catalog) ----------

endpoints.MapGet("/api/v1/mobile/help/topics", async () =>
{
    var topics = new[]
    {
        new MobileHelpTopicDto("help-1", "كيفية دفع الإيجار", "المالية",
            "يمكنك دفع الإيجار عبر صفحة المحفظة في التطبيق.", null),
        new MobileHelpTopicDto("help-2", "كيفية تحديث رقم الهاتف", "الحساب",
            "راسل إدارة المبنى لتحديث رقم هاتفك المسجل.", null),
        new MobileHelpTopicDto("help-3", "كيفية الدخول عبر رمز QR", "الأمن",
            "امسح رمز QR الموجود على باب الشقة للدخول السريع.", null),
    };
    return Results.Ok(new MobileHelpPageResponse(topics));
}).RequireAuthorization("MobileBearer");

// ---------- WhatsApp (real) ----------

endpoints.MapGet("/api/v1/mobile/whatsapp/templates", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] TargetWhatsAppService whatsApp, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) || user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!await access.CanAccessAsync(user, "integration.whatsapp.send", ct) || !await access.HasFeatureAsync(user, "whatsapp", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var index = await whatsApp.GetIndexAsync(buildingId, ct);
    if (index is null) return Results.NotFound();
    var dtos = WhatsAppTemplateService.Templates.Select(t => new MobileWhatsAppTemplateDto(t.Key, t.Value.Name, t.Value.Text, true)).ToList();
    dtos.AddRange(index.SavedTemplates.Select(t => new MobileWhatsAppTemplateDto("saved:" + t.Id.ToString("D"), t.Name, t.Message, true)));
    return Results.Ok(new MobileWhatsAppPageResponse(dtos, index.Apartments.Select(a => new MobileWhatsAppApartmentDto(a.Id, a.Number, a.Owner)).ToArray()));
}).RequireAuthorization("MobileBearer");

// ---------- QR Access links (real) ----------

endpoints.MapGet("/api/v1/mobile/qr/access-links", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    // QrTokenStoreService لا exposes قائمة بالروابط النشطة per building،
    // تُنشأ الروابط عبر endpoint /api/v1/mobile/qr/access-link وتُعرض في صفحة QR.
    return Results.Ok(new MobileQrAccessPageResponse(Array.Empty<MobileQrAccessDto>()));
}).RequireAuthorization("MobileBearer");
    }
}