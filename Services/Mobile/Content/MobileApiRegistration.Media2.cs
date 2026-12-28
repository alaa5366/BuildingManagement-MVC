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
    /// <summary>Maps the Media mobile endpoints (segment 12).</summary>
    private static void MapMediaEndpoints12(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/media/cameras/{cameraId}/hls", async (
    string cameraId, ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] DvrService dvrs,
    [FromServices] MobileStreamTokenService streamTokens, IConfiguration configuration, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var record = await dvrs.GetCameraAsync(cameraId);
    var camera = record?.Camera;
    var device = record?.Device;
    if (camera is null || device is null || !camera.IsActive || !device.IsActive) return Results.NotFound();
    var buildingId = user.FindFirstValue("building_id");
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(buildingId, camera.BuildingId, StringComparison.Ordinal)) return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "dvr_cctv", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(configuration["MediaMtx:HlsBaseUrl"]))
        return Results.Problem(title: "camera-stream-not-configured", statusCode: StatusCodes.Status503ServiceUnavailable);
    var token = streamTokens.Create(camera.Id, TimeSpan.FromMinutes(30));
    return Results.Ok(new MobileCameraHlsResponse(camera.Id, camera.Name,
        "/api/v1/mobile/media/stream?token=" + Uri.EscapeDataString(token) + "&resource=index.m3u8"));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/media/stream", async (
    string token, string resource, [FromServices] MobileStreamTokenService streamTokens,
    [FromServices] IHttpClientFactory httpClientFactory, IConfiguration configuration, CancellationToken ct) =>
{
    if (!streamTokens.TryValidate(token, out var cameraId)) return Results.Unauthorized();
    if (!HlsStreamResourcePolicy.TryNormalize(resource, out var normalized))
        return Results.BadRequest(new { error = "invalid-stream-resource" });
    var configured = configuration["MediaMtx:HlsBaseUrl"];
    if (string.IsNullOrWhiteSpace(configured) ||
        !Uri.TryCreate(configured.TrimEnd('/') + "/", UriKind.Absolute, out var hlsBase))
        return Results.Problem(title: "camera-stream-not-configured", statusCode: StatusCodes.Status503ServiceUnavailable);

    var streamDirectory = new Uri(hlsBase, $"cam_{cameraId}/");
    var upstreamUri = new Uri(streamDirectory, normalized);
    if (!upstreamUri.AbsoluteUri.StartsWith(streamDirectory.AbsoluteUri, StringComparison.Ordinal))
        return Results.BadRequest(new { error = "invalid-stream-resource" });

    using var http = httpClientFactory.CreateClient();
    using var upstream = await http.GetAsync(upstreamUri, HttpCompletionOption.ResponseHeadersRead, ct);
    if (!upstream.IsSuccessStatusCode)
        return Results.StatusCode(StatusCodes.Status502BadGateway);

    if (normalized.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
    {
        var playlist = await upstream.Content.ReadAsStringAsync(ct);
        if (playlist.Length > 512 * 1024)
            return Results.StatusCode(StatusCodes.Status502BadGateway);
        string Proxy(string reference)
        {
            if (!Uri.TryCreate(streamDirectory, reference, out var resolved) ||
                !resolved.AbsoluteUri.StartsWith(streamDirectory.AbsoluteUri, StringComparison.Ordinal)) return "";
            var relative = resolved.AbsolutePath[streamDirectory.AbsolutePath.Length..];
            if (!HlsStreamResourcePolicy.TryNormalize(relative, out var res)) return "";
            return "/api/v1/mobile/media/stream?token=" + Uri.EscapeDataString(token)
                + "&resource=" + Uri.EscapeDataString(res);
        }
        var output = new List<string>();
        foreach (var line in playlist.Replace("\r\n", "\n").Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line)) { output.Add(line); continue; }
            if (line.StartsWith('#'))
            {
                output.Add(System.Text.RegularExpressions.Regex.Replace(line, "URI=\"(?<uri>[^\"]+)\"",
                    match => "URI=\"" + Proxy(match.Groups["uri"].Value) + "\""));
                continue;
            }
            output.Add(Proxy(line.Trim()));
        }
        return Results.Content(string.Join('\n', output), "application/vnd.apple.mpegurl");
    }

    var bytes = await upstream.Content.ReadAsByteArrayAsync(ct);
    if (bytes.Length is 0 or > 20 * 1024 * 1024)
        return Results.StatusCode(StatusCodes.Status502BadGateway);
    var contentType = upstream.Content.Headers.ContentType?.MediaType;
    if (contentType is not ("video/mp2t" or "video/iso.segment" or "video/mp4" or
        "application/octet-stream" or "audio/aac" or "text/vtt"))
        contentType = "application/octet-stream";
    return Results.Bytes(bytes, contentType);
});
    }
}
