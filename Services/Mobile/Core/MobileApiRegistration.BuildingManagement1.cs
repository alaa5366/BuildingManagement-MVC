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


/// <summary>Mobile API endpoints for the BuildingManagement area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the BuildingManagement mobile endpoints (segment 3).</summary>
    private static void MapBuildingManagementEndpoints3(IEndpointRouteBuilder endpoints)
    {

endpoints.MapPatch("/api/v1/mobile/building-management/apartments/{apartmentId}/status", async (
    string apartmentId, MobileApartmentStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IServiceProvider services,
    TargetNotificationsService notifications, IAuditLogger audit, ILoggerFactory logger,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct))
        return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartment = building.Apartments.SingleOrDefault(item => item.Id == apartmentId);
    if (apartment is null) return Results.NotFound();

    var action = request.Action?.Trim().ToLowerInvariant();
    var reason = request.Reason?.Trim();
    string auditAction;
    string title;
    string body;
    string notificationType;
    string icon;
    string severity;
    switch (action)
    {
        case "open" when apartment.Closed:
            apartment.Closed = false;
            apartment.OpenDate = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            apartment.CloseDate = null;
            auditAction = "apartment.opened"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_reopened"; icon = "info"; severity = "warning";
            break;
        case "close" when !apartment.Closed:
            apartment.Closed = true;
            apartment.CloseDate = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            if (!string.IsNullOrWhiteSpace(reason))
                apartment.Notes = string.IsNullOrWhiteSpace(apartment.Notes) ? reason : $"{apartment.Notes}\n{reason}";
            var month = WalletService.CurrentMonthKey();
            var wallet = services.GetRequiredService<WalletService>();
            wallet.RecalculateDistribution(building, month);
            wallet.RecalculateRevenueDistribution(building, month);
            auditAction = "apartment.closed"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_closed"; icon = "info"; severity = "warning";
            break;
        case "disable" when !apartment.Disabled:
            apartment.Disabled = true; apartment.DisabledReason = reason ?? "";
            auditAction = "apartment.disabled"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_disabled"; icon = "info"; severity = "warning";
            break;
        case "enable" when apartment.Disabled:
            apartment.Disabled = false; apartment.DisabledReason = "";
            auditAction = "apartment.enabled"; title = "Apartment status updated";
            body = $"Apartment {apartment.Number} status changed in {building.Name}. {reason}".Trim();
            notificationType = "apartment_enabled"; icon = "info"; severity = "info";
            break;
        case "open" or "close" or "disable" or "enable":
            return Results.Conflict(new { error = "apartment_state_unchanged" });
        default:
            return Results.BadRequest(new { error = "invalid_apartment_action" });
    }

    await buildings.SaveFullAsync(building);
    try { await notifications.CreateResidentDepositNoticeAsync(building.Id, apartment.Id, title, body, ct, notificationType, icon); }
    catch (Exception ex) { logger.CreateLogger("MobileApartmentStatus").LogError(ex, "Mobile apartment status notification failed for {BuildingId}/{ApartmentId}", building.Id, apartment.Id); }
    await audit.LogAsync(auditAction, building.Id, apartment.Id,
        user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
        new { aptNumber = apartment.Number, aptOwner = apartment.Owner, reason = reason ?? "" }, severity);
    return Results.Ok(new { apartmentId = apartment.Id, isClosed = apartment.Closed, isDisabled = apartment.Disabled, disabledReason = apartment.DisabledReason });
}).RequireAuthorization("MobileBearer");
endpoints.MapPut("/api/v1/mobile/building-management/apartments/{apartmentId}", async (
    string apartmentId, MobileApartmentUpdateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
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
            user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
            new { aptNumber = apartment.Number, aptOwner = request.Owner.Trim() }, "info");
        return Results.Ok(new { apartmentId, updated = true });
    }
    catch (DbUpdateConcurrencyException) { return Results.Conflict(new { error = "building_changed_retry" }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/building-management", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct))
        return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();

    var floorLabels = building.Floors.ToDictionary(floor => floor.Id, floor => floor.Label);
    var floors = building.Floors.OrderBy(floor => floor.Order)
        .Select(floor => new MobileFloorManagementDto(floor.Id, floor.Label, floor.Order,
            building.Apartments.Count(apartment => apartment.FloorId == floor.Id), floor.Deleted))
        .ToArray();
    var apartments = building.Apartments
        .OrderBy(apartment => building.Floors.FirstOrDefault(floor => floor.Id == apartment.FloorId)?.Order ?? int.MaxValue)
        .ThenBy(apartment => apartment.Number)
        .Select(apartment => new MobileApartmentManagementDto(
            apartment.Id, apartment.FloorId, floorLabels.GetValueOrDefault(apartment.FloorId, ""),
            apartment.Number, apartment.Label, apartment.Owner, apartment.Phone,
            apartment.MonthlyFee, apartment.Closed, apartment.Disabled, apartment.DisabledReason, apartment.Email, apartment.Notes, apartment.Deleted))
        .ToArray();

    return Results.Ok(new MobileBuildingManagementResponse(
        building.Id, building.Name, building.BuildingNumber, floors, apartments));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/floors", async (
    MobileSuperAdminFloorCreateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, BuildingsService buildings, IAuditLogger audit, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var label = request.Label?.Trim();
    if (string.IsNullOrWhiteSpace(label) || label.Length > 80)
        return Results.BadRequest(new { error = "invalid_floor_label" });
    var (floorId, _) = await buildings.AddFloorAsync(buildingId, label, []);
    await audit.LogAsync("floor.created", buildingId, null, user.FindFirstValue(ClaimTypes.NameIdentifier),
        "admin", new { floorId, label }, "info");
    return Results.Ok(new { floorId, label });
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/building-management/apartments/{apartmentId}", async (
    string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.DeleteApartmentAsync(buildingId, apartmentId, actorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    await residents.SetApartmentAccessAsync(buildingId, apartmentId, true, "Apartment deleted from mobile", actorId);
    await audit.LogAsync("apartment.deleted", buildingId, apartmentId, actorId, "admin", null, "warning");
    return Results.Ok(new { apartmentId, deleted = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/apartments/{apartmentId}/restore", async (
    string apartmentId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.RestoreApartmentAsync(buildingId, apartmentId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    await residents.SetApartmentAccessAsync(buildingId, apartmentId, false, "Apartment restored from mobile", actorId);
    await audit.LogAsync("apartment.restored", buildingId, apartmentId, actorId, "admin", null, "info");
    return Results.Ok(new { apartmentId, restored = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/building-management/floors/{floorId}", async (
    string floorId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartmentIds = building.Apartments.Where(item => item.FloorId == floorId).Select(item => item.Id).ToList();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.DeleteFloorAsync(buildingId, floorId, actorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    foreach (var apartmentId in apartmentIds)
        await residents.SetApartmentAccessAsync(buildingId, apartmentId, true, "Floor deleted from mobile", actorId);
    await audit.LogAsync("floor.deleted", buildingId, null, actorId, "admin", new { floorId }, "warning");
    return Results.Ok(new { floorId, deleted = true });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/building-management/floors/{floorId}/restore", async (
    string floorId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] ResidentsService residents, IAuditLogger audit,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "building_management", ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var apartmentIds = building.Apartments.Where(item => item.FloorId == floorId).Select(item => item.Id).ToList();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    try
    {
        await buildings.RestoreFloorAsync(buildingId, floorId);
    }
    catch (InvalidOperationException) { return Results.NotFound(); }
    foreach (var apartmentId in apartmentIds)
        await residents.SetApartmentAccessAsync(buildingId, apartmentId, false, "Floor restored from mobile", actorId);
    await audit.LogAsync("floor.restored", buildingId, null, actorId, "admin", new { floorId }, "info");
    return Results.Ok(new { floorId, restored = true });
}).RequireAuthorization("MobileBearer");
endpoints.MapGet("/api/v1/mobile/admin/residents", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] ResidentsService residents,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var items = await residents.GetByBuildingAsync(buildingId);
    return Results.Ok(new MobileResidentsResponse(items.Select(item => new MobileResidentManagementDto(
        item.Id, item.ApartmentId, item.Name, item.Phone, item.Whatsapp, item.Email,
        item.IsPrimary, item.IsOwner, item.IsActive, item.IsDisabled, item.DisabledReason, item.AccountStatus)).ToArray()));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/admin/residents", async (
    MobileResidentCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.ApartmentId) || string.IsNullOrWhiteSpace(request.Name) ||
        request.Name.Trim().Length < 2 || request.Name.Length > 160 || (request.Phone?.Length ?? 0) > 40 ||
        (request.Whatsapp?.Length ?? 0) > 40 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_resident_data" });
    try
    {
        var id = await residents.CreateAsync(buildingId, request.ApartmentId, request.Name,
            request.Phone ?? "", request.Whatsapp ?? request.Phone ?? "", request.Email, request.IsPrimary,
            request.IsOwner, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin",
            request.ExistingPersonId, createLoginAccount: true);
        var created = await residents.GetByIdAsync(id.ToString("D"));
        return created is null ? Results.Problem(statusCode: 500) : Results.Ok(new MobileResidentManagementDto(
                created.Id, created.ApartmentId, created.Name, created.Phone, created.Whatsapp,
                created.Email, created.IsPrimary, created.IsOwner, created.IsActive,
                created.IsDisabled, created.DisabledReason, created.AccountStatus));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/admin/residents/{id}", async (
    string id, MobileResidentUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length < 2 || request.Name.Length > 160 ||
        (request.Phone?.Length ?? 0) > 40 || (request.Whatsapp?.Length ?? 0) > 40 || (request.Email?.Length ?? 0) > 254)
        return Results.BadRequest(new { error = "invalid_resident_data" });
    await residents.UpdateAsync(id, request.Name, request.Phone ?? "", request.Whatsapp ?? request.Phone ?? "",
        request.Email, request.IsPrimary, request.IsOwner,
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
    var updated = await residents.GetByIdAsync(id);
    return updated is null ? Results.NotFound() : Results.Ok(new MobileResidentManagementDto(
        updated.Id, updated.ApartmentId, updated.Name, updated.Phone, updated.Whatsapp,
        updated.Email, updated.IsPrimary, updated.IsOwner, updated.IsActive,
        updated.IsDisabled, updated.DisabledReason, updated.AccountStatus));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/admin/residents/{id}/move", async (
    string id, MobileResidentMoveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.TargetApartmentId) || request.TargetApartmentId.Length > 128) return Results.BadRequest(new { error = "invalid_target_apartment" });
    try
    {
        var newId = await residents.MoveAsync(id, request.TargetApartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
        return Results.Ok(new { residentId = newId.ToString("D"), apartmentId = request.TargetApartmentId });
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/admin/residents/{id}/status", async (
    string id, MobileResidentStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    var action = request.Action?.Trim().ToLowerInvariant();
    if (action is not ("enable" or "disable")) return Results.BadRequest(new { error = "invalid_resident_action" });
    if ((request.Reason?.Length ?? 0) > 500) return Results.BadRequest(new { error = "reason_too_long" });
    if (resident.AccountStatus != 1) return Results.Conflict(new { error = "resident_account_requires_verified_enrollment_or_review" });
    await residents.SetDisabledAsync(id, action == "disable", request.Reason,
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
    var updated = await residents.GetByIdAsync(id);
    return updated is null ? Results.NotFound() : Results.Ok(new MobileResidentManagementDto(
        updated.Id, updated.ApartmentId, updated.Name, updated.Phone, updated.Whatsapp,
        updated.Email, updated.IsPrimary, updated.IsOwner, updated.IsActive,
        updated.IsDisabled, updated.DisabledReason, updated.AccountStatus));
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/admin/residents/{id}", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentsService residents, IAuditLogger audit, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct) ||
        !await access.HasFeatureAsync(user, "resident_management", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var resident = await residents.GetByIdAsync(id);
    if (resident is null || !string.Equals(resident.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    try
    {
        await residents.DeleteAsync(id, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin");
        await audit.LogAsync("resident.deleted", buildingId, resident.ApartmentId,
            user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
            new { residentId = id, residentName = resident.Name }, "warning");
        return Results.Ok(new { residentId = id, deleted = true });
    }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");
    }
}
