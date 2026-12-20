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


/// <summary>Mobile API endpoints for the PlatformBuildings area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the PlatformBuildings mobile endpoints (segment 15).</summary>
    private static void MapPlatformBuildingsEndpoints15(IEndpointRouteBuilder endpoints)
    {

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
    }
}
