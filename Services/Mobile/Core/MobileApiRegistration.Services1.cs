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


/// <summary>Mobile API endpoints for the Services area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Services mobile endpoints (segment 18).</summary>
    private static void MapServicesEndpoints18(IEndpointRouteBuilder endpoints)
    {
endpoints.MapGet("/api/v1/mobile/notifications", async (
    ClaimsPrincipal user, int page, int pageSize, MobileRequestAuthorizer access,
    TargetNotificationsService notifications, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "notifications", ct))
        return Results.Forbid();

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
        if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Forbid();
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
    var authorized = (recipientType == "resident" || recipientType == "admin") &&
        await access.IsCurrentContextValidAsync(user, ct) &&
        await access.HasFeatureAsync(user, "notifications", ct);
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
    var authorized = (recipientType == "resident" || recipientType == "admin") &&
        await access.IsCurrentContextValidAsync(user, ct) &&
        await access.HasFeatureAsync(user, "notifications", ct);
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
        !await access.HasFeatureAsync(user, "notifications", ct) ||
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
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/maintenance/records", async (
    MobileMaintenanceRecordRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "maintenance", ct) ||
        !await access.CanAccessAsync(user, "maintenance.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200 ||
        (request.Description?.Length ?? 0) > 4000 || (request.Vendor?.Length ?? 0) > 200 ||
        !DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["record"] = ["بيانات سجل الصيانة غير صحيحة."] });
    try
    {
        var created = await maintenance.AddAsync(buildingId, request.Title, request.Description,
            request.Date, 0m, request.Vendor, request.Status, user.Identity?.Name ?? "mobile-admin", ct);
        return Results.Ok(ToMaintenanceDto(created));
    }
    catch (ArgumentException ex)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["record"] = [ex.Message] });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/maintenance/{id}/record", async (
    string id, MobileMaintenanceRecordRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetMaintenanceService maintenance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "maintenance", ct) ||
        !await access.CanAccessAsync(user, "maintenance.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80 ||
        string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 200 ||
        (request.Description?.Length ?? 0) > 4000 || (request.Vendor?.Length ?? 0) > 200 ||
        !DateOnly.TryParseExact(request.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["record"] = ["بيانات سجل الصيانة غير صحيحة."] });
    try
    {
        var updated = await maintenance.UpdateAsync(buildingId, id, request.Title, request.Description,
            request.Date, 0m, request.Vendor, request.Status, ct);
        return updated is null ? Results.NotFound() : Results.Ok(ToMaintenanceDto(updated));
    }
    catch (ArgumentException ex)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["record"] = [ex.Message] });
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
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["بيانات طلب الصيانة غير صحيحة."] });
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
    }
}
