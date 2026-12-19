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
    /// <summary>Maps the PlatformBuildings mobile endpoints (segment 8).</summary>
    private static void MapPlatformBuildingsEndpoints8(IEndpointRouteBuilder endpoints)
    {

endpoints.MapPost("/api/v1/mobile/superadmin/buildings", async (
    MobileSuperAdminBuildingCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var name = request.Name?.Trim();
    var whatsapp = request.AdminWhatsapp?.Trim();
    var buildingNumber = request.BuildingNumber?.Trim();
    if (string.IsNullOrWhiteSpace(name) || name.Length is < 2 or > 100 ||
        string.IsNullOrWhiteSpace(whatsapp) || !System.Text.RegularExpressions.Regex.IsMatch(whatsapp, @"^\+?\d{7,20}$") ||
        (!string.IsNullOrWhiteSpace(buildingNumber) && !System.Text.RegularExpressions.Regex.IsMatch(buildingNumber, @"^BLD-\d{3}$")) ||
        (request.LogoUrl?.Length ?? 0) > 2048)
        return Results.BadRequest(new { error = "invalid_building_data" });
    try
    {
        var created = await buildings.CreateAsync(name, "", whatsapp, request.LogoUrl?.Trim(),
            string.IsNullOrWhiteSpace(buildingNumber) ? null : buildingNumber,
            request.AddDefaultExpenseCategories, request.AddDefaultRevenueCategories);
        await audit.LogAsync("building.created", created.Id, null,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { created.BuildingNumber, Name = name }, "info");
        return Results.Created($"/api/v1/mobile/superadmin/buildings/{created.Id}",
            new MobileSuperAdminBuildingCreateResponse(created.Id, created.BuildingNumber, name));
    }
    catch (InvalidOperationException)
    {
        return Results.Conflict(new { error = "building_number_already_exists" });
    }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/superadmin/buildings", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var result = await buildings.GetSummariesPagedAsync(Math.Max(1, page), Math.Clamp(pageSize, 1, 50));
    var items = result.Items.Select(building => new MobileSuperAdminBuildingSummary(
        building.Id, building.BuildingNumber, building.Name, building.FloorsCount,
        building.ApartmentsCount, building.AdminWhatsapp)).ToArray();
    return Results.Ok(new MobileSuperAdminBuildingsResponse(items, result.TotalItems,
        result.CurrentPage, result.PageSize, result.TotalPages));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/superadmin/buildings/{buildingId}", async (
    string buildingId, ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var floorLabels = building.Floors.ToDictionary(floor => floor.Id, floor => floor.Label);
    var floors = building.Floors.OrderBy(floor => floor.Order)
        .Select(floor => new MobileFloorManagementDto(floor.Id, floor.Label, floor.Order,
            building.Apartments.Count(apartment => apartment.FloorId == floor.Id))).ToArray();
    var apartments = building.Apartments.OrderBy(apartment => floorLabels.GetValueOrDefault(apartment.FloorId, ""))
        .ThenBy(apartment => apartment.Number)
        .Select(apartment => new MobileApartmentManagementDto(apartment.Id, apartment.FloorId,
            floorLabels.GetValueOrDefault(apartment.FloorId, ""), apartment.Number, apartment.Label,
            apartment.Owner, apartment.Phone, apartment.MonthlyFee, apartment.Closed,
            apartment.Disabled, apartment.DisabledReason, apartment.Email, apartment.Notes)).ToArray();
    return Results.Ok(new MobileBuildingManagementResponse(building.Id, building.Name,
        building.BuildingNumber, floors, apartments));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/buildings/{buildingId}/floors", async (
    string buildingId, MobileSuperAdminFloorCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    var label = request.Label?.Trim();
    if (string.IsNullOrWhiteSpace(label) || label.Length > 80) return Results.BadRequest(new { error = "invalid_floor_label" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    try
    {
        var (floorId, _) = await buildings.AddFloorAsync(buildingId, label, []);
        await audit.LogAsync("floor.created", buildingId, null,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin", new { floorId, label }, "info");
        return Results.Ok(new { floorId, label });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/buildings/{buildingId}/apartments", async (
    string buildingId, MobileSuperAdminApartmentCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.FloorId) || request.FloorId.Length > 128) return Results.BadRequest(new { error = "invalid_floor_id" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    if (!building.Floors.Any(floor => floor.Id == request.FloorId)) return Results.NotFound();
    try
    {
        await buildings.AddApartmentAsync(buildingId, request.FloorId, "", "");
        var updated = await buildings.GetByIdAsync(buildingId);
        var apartment = updated?.Apartments.OrderByDescending(item => item.Number).FirstOrDefault();
        if (apartment is null) return Results.Problem(statusCode: 500);
        await audit.LogAsync("apartment.created", buildingId, apartment.Id,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { apartmentId = apartment.Id, aptNumber = apartment.Number, floorId = apartment.FloorId }, "info");
        return Results.Ok(new { apartment.Id, apartment.Number, apartment.FloorId });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
    catch (InvalidOperationException) { return Results.NotFound(); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/superadmin/buildings/{buildingId}/apartments/{apartmentId}", async (
    string buildingId, string apartmentId, MobileSuperAdminApartmentUpdateRequest request,
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, "buildings.manage", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Owner) || request.Owner.Trim().Length > 160 ||
        (request.Label?.Length ?? 0) > 120 || request.MonthlyFee < 0 || request.MonthlyFee > 100000000 ||
        (request.Notes?.Length ?? 0) > 2000 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_apartment_data" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartment = building.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (apartment is null) return Results.NotFound();
    try
    {
        await buildings.UpdateApartmentAsync(buildingId, apartmentId, request.Owner.Trim(),
            request.Label?.Trim() ?? "", apartment.Phone, "", request.MonthlyFee,
            request.Notes ?? "", request.Email);
        await audit.LogAsync("apartment.updated", buildingId, apartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "superadmin",
            new { aptNumber = apartment.Number, owner = request.Owner.Trim() }, "info");
        return Results.Ok(new { apartmentId, updated = true });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");
    }
}
