using BuildingManagement.Mobile.Application;
using System.Security.Claims;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;

/// <summary>Registers the associated versioned mobile API workflow endpoints.</summary>
public static partial class MobileApiRegistration
{
    private static void MapMobileDvrDeleteEndpoint(IEndpointRouteBuilder endpoints)
    {
        endpoints.MapDelete("/api/v1/mobile/media/dvrs/{id}", async (
            string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
            DvrService dvrs, MediaMtxService media, IAuditLogger audit, CancellationToken ct) =>
        {
            if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.CanAccessAsync(user, AdminPermissions.ManageDvrs, ct) ||
                !await access.HasFeatureAsync(user, "dvr_cctv", ct))
                return Results.Forbid();

            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            var device = await dvrs.GetByIdAsync(id);
            if (device is null || !string.Equals(device.BuildingId, buildingId, StringComparison.Ordinal))
                return Results.NotFound();

            await dvrs.DeleteAsync(id);
            var mediaRemoved = true;
            foreach (var camera in device.Cameras)
            {
                try
                {
                    if (!await media.DeletePathAsync($"cam_{camera.Id}")) mediaRemoved = false;
                }
                catch
                {
                    mediaRemoved = false;
                }
            }

            await audit.LogAsync("media.dvr_deleted", buildingId, null,
                user.FindFirstValue(ClaimTypes.NameIdentifier), "admin",
                new { dvrId = id, cameraCount = device.Cameras.Count, mediaRemoved }, "warning");
            return Results.Ok(new { success = true, dvrId = id, mediaRemoved });
        }).RequireAuthorization("MobileBearer");
    }
}
