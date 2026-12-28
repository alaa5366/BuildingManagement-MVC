using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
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


/// <summary>Mobile API endpoints for the Audit area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Audit mobile endpoints (segment 11).</summary>
    private static void MapAuditEndpoints11(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/superadmin/audit", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IAuditLogger audit,
    string? action, string? severity, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "audit.view.all", ct)) return Results.Forbid();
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

endpoints.MapGet("/api/v1/mobile/superadmin/audit/export.csv", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, IAuditLogger audit,
    HttpContext httpContext, string? action, string? severity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "audit.view.all", ct)) return Results.Forbid();

    var entries = await audit.QueryAsync(
        buildingId: null, apartmentId: null, userId: null,
        action: string.IsNullOrWhiteSpace(action) ? null : action.Trim(),
        severity: string.IsNullOrWhiteSpace(severity) ? null : severity.Trim(),
        limit: 50000);

    var csv = new StringBuilder();
    csv.Append('\\uFEFF');
    void Row(params string[] cells) =>
        csv.AppendLine(string.Join(",", cells.Select(CsvExportSafety.Cell)));

    Row("Date", "Action", "Description", "Severity", "User", "Role", "Building", "Apartment", "Correlation ID");
    foreach (var item in entries)
    {
        Row(item.EffectiveDate.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture),
            item.Action, AuditLogQueryService.LabelAr(item.Action), item.Severity,
            item.UserId ?? "", item.UserRole ?? "", item.BuildingId ?? "",
            item.ApartmentId ?? "", item.CorrelationId ?? "");
    }

    httpContext.Response.Headers["Cache-Control"] = "no-store, no-cache, must-revalidate";
    httpContext.Response.Headers["X-Content-Type-Options"] = "nosniff";
    var bytes = Encoding.UTF8.GetBytes(csv.ToString());
    return Results.File(bytes, "text/csv; charset=utf-8",
        $"audit-log-{DateTime.UtcNow:yyyy-MM-dd-HHmm}.csv");
}).RequireAuthorization("MobileBearer");
    }
}
