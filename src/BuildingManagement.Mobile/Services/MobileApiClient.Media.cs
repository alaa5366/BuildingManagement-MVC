using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public async Task<MobileDvrDevicesResponse?> GetDvrDevicesAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/media/dvrs", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/media/dvrs", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDvrDevicesResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDvrDevicesResponse>(cancellationToken: ct);
    }

    public async Task<MobileCameraHlsResponse?> GetCameraHlsAsync(string accessToken, string cameraId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/media/cameras/{Uri.EscapeDataString(cameraId)}/hls";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileCameraHlsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileCameraHlsResponse>(cancellationToken: ct);
    }

    public Task<MobileDvrDeviceDto?> CreateDvrAsync(string accessToken, MobileDvrCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileDvrDeviceDto>(HttpMethod.Post, "api/v1/mobile/media/dvrs", accessToken, request, ct);

    public Task<MobileMediaMutationResponse?> UpdateDvrAsync(string accessToken, string id, MobileDvrUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileMediaMutationResponse>(HttpMethod.Put,
            $"api/v1/mobile/media/dvrs/{Uri.EscapeDataString(id)}", accessToken, request, ct);

    public Task<MobileMediaMutationResponse?> AddCameraAsync(string accessToken, string dvrId, MobileCameraCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileMediaMutationResponse>(HttpMethod.Post,
            $"api/v1/mobile/media/dvrs/{Uri.EscapeDataString(dvrId)}/cameras", accessToken, request, ct);

    public Task<MobileMediaMutationResponse?> UpdateCameraAsync(
        string accessToken, string dvrId, string cameraId, MobileCameraUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileMediaMutationResponse>(HttpMethod.Put,
            $"api/v1/mobile/media/dvrs/{Uri.EscapeDataString(dvrId)}/cameras/{Uri.EscapeDataString(cameraId)}",
            accessToken, request, ct);

    public Task<object?> DeleteCameraAsync(string accessToken, string dvrId, string cameraId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Delete,
            $"api/v1/mobile/media/dvrs/{Uri.EscapeDataString(dvrId)}/cameras/{Uri.EscapeDataString(cameraId)}",
            accessToken, null, ct);
}
