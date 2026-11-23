using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  CamerasController	عرض الكاميرات المباشر (HLS via MediaMTX)
// ============================================================
/// <summary>
/// Live camera viewing for residents/admins and camera management for a building.
/// </summary>
/// <remarks>
/// Access: platform SuperAdmin, building Admin or Resident in the matching building context.
/// </remarks>
[Authorize(Roles = "superadmin,admin,resident")]
[AdminPermission(BuildingManagementMvc.Models.AdminPermissions.ViewCameras)]
[BuildingManagementMvc.Attributes.PlanFeature("dvr_cctv")]
public class CamerasController : Controller
{
    private readonly IDbContextFactory<AppDbContext> _sqlFactory;
    private readonly DvrService _dvrService;
    private readonly IConfiguration _config;
    private readonly ILogger<CamerasController> _log;
    private readonly IWebHostEnvironment _env;
    private readonly IHttpClientFactory _httpClientFactory;

    /// <summary>
    /// Initializes a new instance of the <see cref="CamerasController"/> class.
    /// </summary>
    public CamerasController(
        IDbContextFactory<AppDbContext> sqlFactory,
        DvrService dvrService,
        IConfiguration config,
        ILogger<CamerasController> log,
        IWebHostEnvironment env,
        IHttpClientFactory httpClientFactory)
    {
        _sqlFactory = sqlFactory;
        _dvrService = dvrService;
        _config = config;
        _log = log;
        _env = env;
        _httpClientFactory = httpClientFactory;
    }

    // ============================================================
    // Live View
    // ============================================================
    /// <summary>
    /// Shows the live camera wall of a building.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> Live(string? buildingId)
    {
        // SuperAdmin بدون buildingId → صفحة اختيار العمارة
        if (User.IsInRole("superadmin") && string.IsNullOrEmpty(buildingId))
        {
            return RedirectToAction("Index", "Dvrs");
        }

        if (string.IsNullOrEmpty(buildingId))
            return NotFound();

        // التحقق من الصلاحية
        if (!CanViewBuilding(buildingId))
            return Forbid();

        await using var db = await _sqlFactory.CreateDbContextAsync();
        var buildingName = await db.Buildings.AsNoTracking()
            .Where(building => building.Id == buildingId)
            .Select(building => building.Name)
            .FirstOrDefaultAsync();
        if (buildingName is null) return NotFound();

        var devices = await _dvrService.GetByBuildingAsync(buildingId);
        var cameras = devices.Where(device => device.IsActive)
            .SelectMany(device => device.Cameras.Where(camera => camera.IsActive))
            .OrderBy(camera => camera.Name).ToList();

        ViewBag.BuildingName = buildingName;
        ViewBag.BuildingId = buildingId;
        return View(cameras);
    }

    // ============================================================
    // Get HLS URL — ✅ HLS مباشر من MediaMTX
    // ============================================================
    /// <summary>
    /// Gets the HLS URL.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> GetHlsUrl(string cameraId)
    {
        var cameraRecord = await _dvrService.GetCameraAsync(cameraId);
        var cam = cameraRecord?.Camera;
        var dvr = cameraRecord?.Device;
        if (cam is null || dvr is null || !cam.IsActive || !dvr.IsActive)
            return NotFound();

        if (!CanViewBuilding(cam.BuildingId))
            return Forbid();

        if (!TryGetHlsBaseUri(out _))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "camera-stream-not-configured" });

        // The browser receives an application URL, never the raw MediaMTX origin.
        // Every playlist/segment request re-runs authentication, tenant feature and building checks.
        var hlsUrl = Url.Action(nameof(Stream), "Cameras", new
        {
            cameraId = cam.Id,
            resource = "index.m3u8"
        });
        if (string.IsNullOrWhiteSpace(hlsUrl))
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "camera-stream-route-unavailable" });

        return Json(new { cameraId, name = cam.Name, hlsUrl });
    }

    /// <summary>Proxies an HLS playlist or segment after rechecking the caller's current building scope.</summary>
    [HttpGet]
    public async Task<IActionResult> Stream(
        string cameraId, string resource, CancellationToken cancellationToken)
    {
        if (!HlsStreamResourcePolicy.TryNormalize(resource, out var normalizedResource))
            return BadRequest(new { error = "invalid-stream-resource" });

        var cameraRecord = await _dvrService.GetCameraAsync(cameraId);
        var cam = cameraRecord?.Camera;
        var dvr = cameraRecord?.Device;
        if (cam is null || dvr is null || !cam.IsActive || !dvr.IsActive)
            return NotFound();
        if (!CanViewBuilding(cam.BuildingId))
            return Forbid();
        if (!TryGetHlsBaseUri(out var hlsBaseUri) || hlsBaseUri is null)
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { error = "camera-stream-not-configured" });

        var streamDirectory = new Uri(hlsBaseUri.AbsoluteUri.TrimEnd('/') + $"/cam_{cam.Id}/");
        var upstreamUri = new Uri(streamDirectory, normalizedResource);
        using var response = await _httpClientFactory.CreateClient().GetAsync(
            upstreamUri, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            _log.LogWarning("MediaMTX returned {StatusCode} for camera {CameraId} resource {Resource}",
                (int)response.StatusCode, cam.Id, normalizedResource);
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "camera-stream-upstream-unavailable" });
        }

        Response.Headers["Cache-Control"] = "private, no-store";
        if (normalizedResource.EndsWith(".m3u8", StringComparison.OrdinalIgnoreCase))
        {
            var playlist = await response.Content.ReadAsStringAsync(cancellationToken);
            if (playlist.Length > 512 * 1024)
                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "camera-playlist-too-large" });

            if (!TryRewritePlaylist(playlist, cam.Id, streamDirectory, out var rewritten))
                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "camera-playlist-invalid" });
            return Content(rewritten, "application/vnd.apple.mpegurl", Encoding.UTF8);
        }

        if (response.Content.Headers.ContentLength is > 20 * 1024 * 1024)
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "camera-segment-size-invalid" });

        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken);
        if (bytes.Length == 0 || bytes.Length > 20 * 1024 * 1024)
            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "camera-segment-size-invalid" });

        var contentType = response.Content.Headers.ContentType?.MediaType;
        if (contentType is not ("video/mp2t" or "video/iso.segment" or "video/mp4" or
            "application/octet-stream" or "audio/aac" or "text/vtt"))
            contentType = "application/octet-stream";
        return File(bytes, contentType);
    }

    private bool CanViewBuilding(string buildingId)
    {
        if (User.IsInRole("superadmin")) return true;
        if (!User.IsInRole("admin") && !User.IsInRole("resident")) return false;
        return string.Equals(User.FindFirst("buildingId")?.Value, buildingId, StringComparison.Ordinal);
    }

    private bool TryGetHlsBaseUri(out Uri? hlsBaseUri)
    {
        hlsBaseUri = null;
        var configured = _config["MediaMtx:HlsBaseUrl"];
        if (string.IsNullOrWhiteSpace(configured))
        {
            if (!_env.IsDevelopment())
            {
                _log.LogError("MediaMtx:HlsBaseUrl is not configured for a non-development environment.");
                return false;
            }
            configured = "http://localhost:8888";
        }

        if (!Uri.TryCreate(configured, UriKind.Absolute, out var parsed) ||
            (parsed.Scheme != Uri.UriSchemeHttp && parsed.Scheme != Uri.UriSchemeHttps) ||
            (!_env.IsDevelopment() && parsed.IsLoopback) ||
            !string.IsNullOrEmpty(parsed.UserInfo) || !string.IsNullOrEmpty(parsed.Query) ||
            !string.IsNullOrEmpty(parsed.Fragment))
            return false;

        hlsBaseUri = new Uri(parsed.AbsoluteUri.TrimEnd('/') + "/");
        return true;
    }

    private bool TryRewritePlaylist(
        string playlist, string cameraId, Uri streamDirectory, out string rewritten)
    {
        var output = new List<string>();
        foreach (var line in playlist.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                output.Add(line);
                continue;
            }

            if (line.StartsWith('#'))
            {
                var changed = Regex.Replace(line, @"URI=""(?<uri>[^""]+)""", match =>
                {
                    if (!TryResolvePlaylistResource(match.Groups["uri"].Value, streamDirectory, out var resource))
                        return "URI=\"\"";
                    return "URI=\"" + BuildProxyUrl(cameraId, resource) + "\"";
                });
                if (changed.Contains("URI=\"\"", StringComparison.Ordinal))
                {
                    rewritten = string.Empty;
                    return false;
                }
                output.Add(changed);
                continue;
            }

            if (!TryResolvePlaylistResource(line.Trim(), streamDirectory, out var segmentResource))
            {
                rewritten = string.Empty;
                return false;
            }
            var proxyUrl = BuildProxyUrl(cameraId, segmentResource);
            if (string.IsNullOrWhiteSpace(proxyUrl))
            {
                rewritten = string.Empty;
                return false;
            }
            output.Add(proxyUrl);
        }

        rewritten = string.Join('\n', output);
        return true;
    }

    private bool TryResolvePlaylistResource(string reference, Uri streamDirectory, out string resource)
    {
        resource = string.Empty;
        if (!Uri.TryCreate(streamDirectory, reference, out var resolved) ||
            !string.Equals(resolved.Scheme, streamDirectory.Scheme, StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(resolved.Authority, streamDirectory.Authority, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(resolved.Query) || !string.IsNullOrEmpty(resolved.Fragment) ||
            !resolved.AbsolutePath.StartsWith(streamDirectory.AbsolutePath, StringComparison.Ordinal))
            return false;

        var relative = resolved.AbsolutePath[streamDirectory.AbsolutePath.Length..];
        return HlsStreamResourcePolicy.TryNormalize(relative, out resource);
    }

    private string BuildProxyUrl(string cameraId, string resource) =>
        Url.Action(nameof(Stream), "Cameras", new { cameraId, resource }) ?? string.Empty;
}
