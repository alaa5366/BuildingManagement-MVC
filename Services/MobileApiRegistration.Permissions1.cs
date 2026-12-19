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


/// <summary>Mobile API endpoints for the Permissions area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Permissions mobile endpoints (segment 25).</summary>
    private static void MapPermissionsEndpoints25(IEndpointRouteBuilder endpoints)
    {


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
    }
}
