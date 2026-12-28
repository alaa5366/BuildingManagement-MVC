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


/// <summary>Mobile API endpoints for the Media area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Media mobile endpoints (segment 4).</summary>
    private static void MapMediaEndpoints4(IEndpointRouteBuilder endpoints)
    {
// Mobile DVR and camera management. All resources are scoped to the authenticated building.
endpoints.MapGet("/api/v1/mobile/media/dvrs", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] DvrService dvrs, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var items = await dvrs.GetByBuildingAsync(buildingId);
    return Results.Ok(new MobileDvrDevicesResponse(items.Select(device => new MobileDvrDeviceDto(
        device.Id, device.BuildingId, device.Name, device.IpAddress, device.Port, device.Brand,
        device.Username, device.IsActive, device.Cameras.Select(camera => new MobileCameraDto(
            camera.Id, camera.Name, camera.Channel, camera.RtspPath, camera.IsActive)).ToArray())).ToArray()));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/media/dvrs", async (
    MobileDvrCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] DvrService dvrs, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        !DvrNetworkPolicy.IsAllowedEndpoint(request.IpAddress, request.Port) ||
        (request.Brand?.Length ?? 0) > 60 || (request.Username?.Length ?? 0) > 120 ||
        (request.Password?.Length ?? 0) > 512)
        return Results.BadRequest(new { error = "invalid_dvr_data" });
    try
    {
        var id = await dvrs.CreateAsync(buildingId, request.Name, request.IpAddress, request.Port,
            request.Brand, request.Username, request.Password);
        var created = await dvrs.GetByIdAsync(id);
        if (created is null) return Results.Problem(statusCode: 500);
        return Results.Ok(new MobileDvrDeviceDto(created.Id, created.BuildingId, created.Name,
            created.IpAddress, created.Port, created.Brand, created.Username, created.IsActive,
            created.Cameras.Select(camera => new MobileCameraDto(camera.Id, camera.Name,
                camera.Channel, camera.RtspPath, camera.IsActive)).ToArray()));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/media/dvrs/{id}", async (
    string id, MobileDvrUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] DvrService dvrs, [FromServices] MediaMtxService media, ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var existing = await dvrs.GetByIdAsync(id);
    if (existing is null || !string.Equals(existing.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        !DvrNetworkPolicy.IsAllowedEndpoint(request.IpAddress, request.Port) ||
        (request.Brand?.Length ?? 0) > 60 || (request.Username?.Length ?? 0) > 120 ||
        (request.NewPassword?.Length ?? 0) > 512)
        return Results.BadRequest(new { error = "invalid_dvr_data" });
    try
    {
        await dvrs.UpdateAsync(id, request.Name, request.IpAddress, request.Port, request.Brand,
            request.Username, request.NewPassword, request.IsActive);
        var updated = await dvrs.GetByIdAsync(id);
        if (updated is null) return Results.NotFound();
        var mediaSynced = true;
        if (!updated.IsActive)
        {
            foreach (var camera in updated.Cameras)
                if (!await media.DeletePathAsync($"cam_{camera.Id}")) mediaSynced = false;
        }
        else if (updated.Cameras.Any(camera => camera.IsActive))
        {
            try
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                foreach (var camera in updated.Cameras.Where(camera => camera.IsActive))
                {
                    var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                        ? MediaMtxService.GetDefaultRtspPath(updated.Brand, camera.Channel) : camera.RtspPath;
                    var source = MediaMtxService.BuildRtspUrl(updated.IpAddress, updated.Port,
                        updated.Username, password, path);
                    if (!await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source)) mediaSynced = false;
                }
            }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("MobileDvr").LogWarning(ex,
                    "Mobile DVR stream reconciliation failed for {DvrId}", id);
                mediaSynced = false;
            }
        }
        var dto = new MobileDvrDeviceDto(updated.Id, updated.BuildingId, updated.Name,
            updated.IpAddress, updated.Port, updated.Brand, updated.Username, updated.IsActive,
            updated.Cameras.Select(camera => new MobileCameraDto(camera.Id, camera.Name,
                camera.Channel, camera.RtspPath, camera.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "saved" : "saved_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (KeyNotFoundException) { return Results.NotFound(); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/media/dvrs/{id}/cameras", async (
    string id, MobileCameraCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] DvrService dvrs, [FromServices] MediaMtxService media, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var device = await dvrs.GetByIdAsync(id);
    if (device is null || !string.Equals(device.BuildingId, buildingId, StringComparison.Ordinal)) return Results.NotFound();
    if (!device.IsActive) return Results.Conflict(new { error = "dvr_inactive" });
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        request.Channel is < 1 or > 256 || (request.RtspPath?.Length ?? 0) > 256 ||
        !DvrNetworkPolicy.IsSafeRelativeRtspPath(request.RtspPath))
        return Results.BadRequest(new { error = "invalid_camera_data" });
    try
    {
        var cameraId = await dvrs.AddCameraAsync(id, request.Name, request.Channel, request.RtspPath ?? "");
        var updated = await dvrs.GetByIdAsync(id);
        var camera = updated?.Cameras.SingleOrDefault(item => item.Id == cameraId);
        if (updated is null || camera is null) return Results.Problem(statusCode: 500);
        var mediaSynced = true;
        if (updated.IsActive)
        {
            try
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                    ? MediaMtxService.GetDefaultRtspPath(updated.Brand, camera.Channel) : camera.RtspPath;
                var source = MediaMtxService.BuildRtspUrl(updated.IpAddress, updated.Port,
                    updated.Username, password, path);
                mediaSynced = await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source);
            }
            catch { mediaSynced = false; }
        }
        var dto = new MobileDvrDeviceDto(updated.Id, updated.BuildingId, updated.Name,
            updated.IpAddress, updated.Port, updated.Brand, updated.Username, updated.IsActive,
            updated.Cameras.Select(item => new MobileCameraDto(item.Id, item.Name,
                item.Channel, item.RtspPath, item.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "camera_added" : "camera_added_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (KeyNotFoundException) { return Results.Conflict(new { error = "dvr_inactive" }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/media/dvrs/{id}/cameras/{cameraId}", async (
    string id, string cameraId, MobileCameraUpdateRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] DvrService dvrs, [FromServices] MediaMtxService media,
    ILoggerFactory loggerFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();

    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var cameraRecord = await dvrs.GetCameraAsync(cameraId);
    if (cameraRecord is null ||
        !string.Equals(cameraRecord.Value.Device.BuildingId, buildingId, StringComparison.Ordinal) ||
        !string.Equals(cameraRecord.Value.Device.Id, id, StringComparison.Ordinal))
        return Results.NotFound();

    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 120 ||
        request.Channel is < 1 or > 256 || (request.RtspPath?.Length ?? 0) > 256 ||
        !DvrNetworkPolicy.IsSafeRelativeRtspPath(request.RtspPath))
        return Results.BadRequest(new { error = "invalid_camera_data" });

    try
    {
        if (!await dvrs.UpdateCameraAsync(cameraId, id, request.Name, request.Channel,
            request.RtspPath ?? "", request.IsActive))
            return Results.NotFound();

        var updated = await dvrs.GetCameraAsync(cameraId);
        if (updated is null) return Results.NotFound();
        var device = updated.Value.Device;
        var camera = updated.Value.Camera;
        var mediaSynced = true;
        try
        {
            if (!device.IsActive || !camera.IsActive)
            {
                mediaSynced = await media.DeletePathAsync($"cam_{camera.Id}");
            }
            else
            {
                var password = await dvrs.GetDecryptedPasswordAsync(id);
                var path = string.IsNullOrWhiteSpace(camera.RtspPath)
                    ? MediaMtxService.GetDefaultRtspPath(device.Brand, camera.Channel) : camera.RtspPath;
                var source = MediaMtxService.BuildRtspUrl(device.IpAddress, device.Port,
                    device.Username, password, path);
                mediaSynced = await media.AddOrUpdatePathAsync($"cam_{camera.Id}", source);
            }
        }
        catch (Exception ex)
        {
            loggerFactory.CreateLogger("MobileCamera").LogWarning(ex,
                "Mobile camera stream reconciliation failed for {CameraId}", cameraId);
            mediaSynced = false;
        }

        var fullDevice = await dvrs.GetByIdAsync(id);
        if (fullDevice is null) return Results.NotFound();
        var dto = new MobileDvrDeviceDto(fullDevice.Id, fullDevice.BuildingId, fullDevice.Name,
            fullDevice.IpAddress, fullDevice.Port, fullDevice.Brand, fullDevice.Username, fullDevice.IsActive,
            fullDevice.Cameras.Select(item => new MobileCameraDto(item.Id, item.Name,
                item.Channel, item.RtspPath, item.IsActive)).ToArray());
        return Results.Ok(new MobileMediaMutationResponse(mediaSynced,
            mediaSynced ? "camera_updated" : "camera_updated_media_sync_pending", dto));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/media/dvrs/{id}/cameras/{cameraId}", async (
    string id, string cameraId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] DvrService dvrs, [FromServices] MediaMtxService media, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCameras, ct) ||
        !await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var camera = await dvrs.GetCameraAsync(cameraId);
    if (camera is null || !string.Equals(camera.Value.Device.BuildingId, buildingId, StringComparison.Ordinal) ||
        !string.Equals(camera.Value.Device.Id, id, StringComparison.Ordinal)) return Results.NotFound();
    if (!await dvrs.DeleteCameraAsync(cameraId, id)) return Results.NotFound();
    var mediaRemoved = await media.DeletePathAsync($"cam_{cameraId}");
    return Results.Ok(new { success = true, mediaRemoved });
}).RequireAuthorization("MobileBearer");

// ---------- Media stream ----------

endpoints.MapGet("/api/v1/mobile/media/stream-catalog", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] DvrService dvrs,
    CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();

    var items = await dvrs.GetByBuildingAsync(buildingId);
    return Results.Ok(new { streams = items.Select(device => new {
        dvrId = device.Id,
        name = device.Name,
        cameras = device.Cameras.Select(c => new {
            cameraId = c.Id,
            channel = c.Channel,
            name = c.Name,
            isActive = c.IsActive
        })
    }).ToArray() });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/media/dvrs/{cameraId}/hls", async (
    string cameraId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] DvrService dvrs, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();

    var camera = await dvrs.GetCameraAsync(cameraId);
    if (camera is null ||
        !string.Equals(camera.Value.Device.BuildingId, buildingId, StringComparison.Ordinal))
        return Results.NotFound();

    var hlsUrl = $"/media/hls/cam_{cameraId}/playlist.m3u8";
    return Results.Ok(new { cameraId, hlsUrl, deviceId = camera.Value.Device.Id });
}).RequireAuthorization("MobileBearer");
    }
}
