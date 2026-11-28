using System.Net.Http.Json;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Registers camera streams with the MediaMTX media server.
/// </summary>
public class MediaMtxService
{
    private readonly HttpClient _http;
    private readonly ILogger<MediaMtxService> _log;

    /// <summary>
    /// Initializes a new instance of the <see cref="MediaMtxService"/> class.
    /// </summary>
    public MediaMtxService(HttpClient http, IConfiguration config, ILogger<MediaMtxService> log)
    {
        _http = http;
        _log = log;

        var baseUrl = config["MediaMtx:ApiUrl"] ?? "http://mediamtx:9997/";
        _http.BaseAddress = new Uri(baseUrl);
    }

    /// <summary>
    /// Adds the or update path.
    /// </summary>
    public async Task<bool> AddOrUpdatePathAsync(string pathName, string rtspUrl)
    {
        try
        {
            var body = new
            {
                source = rtspUrl,
                sourceOnDemand = true  // يفتح الـ stream لما حد يتفرج
            };
            if (string.IsNullOrWhiteSpace(pathName) ||
                !System.Text.RegularExpressions.Regex.IsMatch(pathName, @"^[A-Za-z0-9_-]{1,128}$"))
                return false;

            // Replace an existing path first; create it only when it does not exist.
            // The previous implementation always called /add, which cannot update an
            // already registered camera after its DVR address or credentials change.
            var escapedPathName = Uri.EscapeDataString(pathName);
            var res = await _http.PostAsJsonAsync($"v3/config/paths/replace/{escapedPathName}", body);
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound)
                res = await _http.PostAsJsonAsync($"v3/config/paths/add/{escapedPathName}", body);

            if (!res.IsSuccessStatusCode)
            {
                var err = await res.Content.ReadAsStringAsync();
                _log.LogError("MediaMTX path reconciliation failed for {PathName}: {Err}", pathName, err);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "MediaMTX connection failed");
            return false;
        }
    }

    /// <summary>
    /// Deletes the path.
    /// </summary>
    public async Task<bool> DeletePathAsync(string pathName)
    {
        try
        {
            var res = await _http.PostAsync($"v3/config/paths/delete/{pathName}", null);
            return res.IsSuccessStatusCode || res.StatusCode == System.Net.HttpStatusCode.NotFound;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "MediaMTX delete path failed");
            return false;
        }
    }

    /// <summary>
    /// Builds the RTSP URL.
    /// </summary>
    public static string BuildRtspUrl(
        string ip, int port, string username, string password, string rtspPath)
    {
        if (!DvrNetworkPolicy.IsAllowedEndpoint(ip, port) || !DvrNetworkPolicy.IsSafeRelativeRtspPath(rtspPath))
            throw new ArgumentException("RTSP source is outside the allowed private-network policy.");
        var userInfo = string.IsNullOrEmpty(username)
            ? ""
            : $"{Uri.EscapeDataString(username)}:{Uri.EscapeDataString(password)}@";
        return $"rtsp://{userInfo}{ip}:{port}/{rtspPath.TrimStart('/')}";
    }

    /// <summary>
    /// Gets the default RTSP path.
    /// </summary>
    public static string GetDefaultRtspPath(string brand, int channel)
    {
        return brand?.ToLowerInvariant() switch
        {
            "hikvision" => $"Streaming/Channels/{channel}01",     // 101, 201, 301
            "dahua" => $"cam/realmonitor?channel={channel}&subtype=0",
            "onvif" => $"onvif1",
            _ => $"ch{channel}"
        };
    }
}
