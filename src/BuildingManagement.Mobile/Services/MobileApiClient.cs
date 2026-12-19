using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public static class MobileApiSettings
{
    // Production API shares the existing BuildingManagement website origin.
    public const string ProductionUrl = "https://building-management.runasp.net/";

    // Debug builds talk to the local development server by default: the Android
    // emulator reaches the host machine through 10.0.2.2, other targets use localhost.
    public static string BaseUrl { get; set; } =
#if DEBUG
        Microsoft.Maui.Devices.DeviceInfo.Platform == Microsoft.Maui.Devices.DevicePlatform.Android
            ? "http://10.0.2.2:8080/"
            : "http://localhost:8080/";
#else
        ProductionUrl;
#endif
}

public sealed partial class MobileApiClient(HttpClient http)
{
    public void ConfigureBaseAddress()
    {
        var uri = new Uri(MobileApiSettings.BaseUrl, UriKind.Absolute);
#if !DEBUG
        if (uri.Scheme != Uri.UriSchemeHttps)
            throw new InvalidOperationException("The mobile API must use HTTPS.");
#endif
        http.BaseAddress = uri;
    }

    public async Task<MobileLoginResponse?> LoginAsync(MobileLoginRequest request, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/v1/mobile/auth/login", request, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            throw MobileApiException.FromResponse((int)response.StatusCode, body);
        }
        return await response.Content.ReadFromJsonAsync<MobileLoginResponse>(cancellationToken: ct);
    }

    public async Task<MobileLoginResponse?> VerifyMfaAsync(string challengeToken, string code, string deviceId, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/v1/mobile/auth/mfa/verify",
            new MobileMfaVerifyRequest(challengeToken, code, deviceId), ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileLoginResponse>(cancellationToken: ct);
    }

    public async Task<MobileRefreshResponse?> RefreshAsync(string refreshToken, string deviceId, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/v1/mobile/auth/refresh", new MobileRefreshRequest(refreshToken, deviceId), ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized) return null;
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileRefreshResponse>(cancellationToken: ct);
    }

    public async Task<MobileMeResponse?> GetMeAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/me", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/me", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMeResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMeResponse>(cancellationToken: ct);
    }

    public Task<object?> UpdateApartmentDetailsAsync(string accessToken, string apartmentId, MobileApartmentUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Put,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}", accessToken, request, ct);
    public Task<MobileApartmentStatusResponse?> SetApartmentStatusAsync(
        string accessToken, string apartmentId, string action, string? reason = null, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileApartmentStatusResponse>(HttpMethod.Patch,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/status",
            accessToken, new MobileApartmentStatusRequest(action, reason), ct);
    public async Task<MobileBuildingManagementResponse?> GetBuildingManagementAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/building-management", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/building-management", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileBuildingManagementResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileBuildingManagementResponse>(cancellationToken: ct);
    }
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

    public async Task<MobileMfaSetupResponse?> BeginMfaSetupAsync(string accessToken, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/settings/mfa/setup") { Content = JsonContent.Create(new { }) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/settings/mfa/setup") { Content = JsonContent.Create(new { }) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMfaSetupResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMfaSetupResponse>(cancellationToken: ct);
    }

    public async Task<MobileMfaRecoveryCodesResponse?> EnableMfaAsync(string accessToken, string setupToken, string code, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/settings/mfa/enable")
            {
                Content = JsonContent.Create(new MobileMfaEnableRequest(setupToken, code))
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMfaRecoveryCodesResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMfaRecoveryCodesResponse>(cancellationToken: ct);
    }

    public async Task DisableMfaAsync(string accessToken, string code, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/settings/mfa/disable")
            {
                Content = JsonContent.Create(new MobileMfaDisableRequest(code))
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task VerifyMfaForSettingsAsync(string accessToken, string code, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/settings/mfa/verify")
            {
                Content = JsonContent.Create(new MobileMfaSettingsVerifyRequest(code))
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task<MobileOwnSettingsResponse?> GetOwnSettingsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/own", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/own", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileOwnSettingsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileOwnSettingsResponse>(cancellationToken: ct);
    }

    public async Task SaveOwnSettingsAsync(string accessToken, MobileOwnSettingsUpdateRequest request, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, "api/v1/mobile/settings/own")
            {
                Content = JsonContent.Create(request)
            };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task<IReadOnlyList<MobileBuildingOptionDto>?> GetSettingsBuildingsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/buildings", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/buildings", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<IReadOnlyList<MobileBuildingOptionDto>>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<IReadOnlyList<MobileBuildingOptionDto>>(cancellationToken: ct);
    }

    public async Task<MobileBuildingSettingsResponse?> GetBuildingSettingsAsync(string accessToken, string? buildingId = null, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/settings/building" + (string.IsNullOrWhiteSpace(buildingId) ? "" : "?buildingId=" + Uri.EscapeDataString(buildingId));
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileBuildingSettingsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileBuildingSettingsResponse>(cancellationToken: ct);
    }

    public async Task SaveBuildingSettingsAsync(string accessToken, MobileBuildingSettingsUpdateRequest request, string? buildingId = null, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/settings/building" + (string.IsNullOrWhiteSpace(buildingId) ? "" : "?buildingId=" + Uri.EscapeDataString(buildingId));
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(request) };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task<MobileGlobalSettingsResponse?> GetGlobalSettingsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/global", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/settings/global", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileGlobalSettingsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileGlobalSettingsResponse>(cancellationToken: ct);
    }

    public async Task SaveGlobalSettingsAsync(string accessToken, MobileGlobalSettingsUpdateRequest request, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(HttpMethod.Put, "api/v1/mobile/settings/global") { Content = JsonContent.Create(request) };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task<MobileNotificationsPageResponse?> GetNotificationsAsync(
        string accessToken, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/notifications?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 100)}";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileNotificationsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileNotificationsPageResponse>(cancellationToken: ct);
    }

    public Task<MobileNotificationsPageResponse?> GetAnnouncementsAsync(string accessToken, int page = 1, int pageSize = 20, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileNotificationsPageResponse>(HttpMethod.Get,
            $"api/v1/mobile/announcements?page={page}&pageSize={pageSize}", accessToken, null, ct);

    public async Task<MobileAnnouncementCreatedResponse?> CreateAnnouncementAsync(
        string accessToken, MobileAnnouncementCreateRequest request, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/announcements")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/announcements")
            {
                Content = JsonContent.Create(request)
            };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileAnnouncementCreatedResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileAnnouncementCreatedResponse>(cancellationToken: ct);
    }

    public async Task<MobileMaintenancePageResponse?> GetMaintenanceAsync(
        string accessToken, int page = 1, int pageSize = 20, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/maintenance?page={Math.Max(1, page)}&pageSize={Math.Clamp(pageSize, 1, 100)}";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMaintenancePageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMaintenancePageResponse>(cancellationToken: ct);
    }

    public async Task<MobileMaintenanceDto?> CreateMaintenanceRequestAsync(
        string accessToken, MobileMaintenanceCreateRequest request, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/maintenance")
        {
            Content = JsonContent.Create(request)
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/maintenance")
            {
                Content = JsonContent.Create(request)
            };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMaintenanceDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMaintenanceDto>(cancellationToken: ct);
    }

    public Task<object?> DeleteMaintenanceRequestAsync(string accessToken, string requestId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Delete,
            $"api/v1/mobile/maintenance/{Uri.EscapeDataString(requestId)}", accessToken, null, ct);

    public Task<MobileFinanceRecordMutationResponse?> PostMaintenanceExpenseAsync(
        string accessToken, string requestId, decimal amount, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinanceRecordMutationResponse>(HttpMethod.Post,
            $"api/v1/mobile/maintenance/{Uri.EscapeDataString(requestId)}/post-expense",
            accessToken, new MobileMaintenancePostExpenseRequest(amount), ct);

    public async Task<MobileMaintenanceDto?> UpdateMaintenanceStatusAsync(
        string accessToken, string id, string status, string? reason = null, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/maintenance/{Uri.EscapeDataString(id)}/status";
        using var message = new HttpRequestMessage(HttpMethod.Patch, path)
        {
            Content = JsonContent.Create(new MobileMaintenanceStatusRequest(status, reason))
        };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Patch, path)
            {
                Content = JsonContent.Create(new MobileMaintenanceStatusRequest(status, reason))
            };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileMaintenanceDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileMaintenanceDto>(cancellationToken: ct);
    }
    public Task<MobileSuperAdminBuildingCreateResponse?> CreateSuperAdminBuildingAsync(string accessToken, MobileSuperAdminBuildingCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileSuperAdminBuildingCreateResponse>(HttpMethod.Post,
            "api/v1/mobile/superadmin/buildings", accessToken, request, ct);
    public Task<MobileSuperAdminBuildingsResponse?> GetSuperAdminBuildingsAsync(string accessToken, int page = 1, int pageSize = 25, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileSuperAdminBuildingsResponse>(HttpMethod.Get,
            $"api/v1/mobile/superadmin/buildings?page={page}&pageSize={pageSize}", accessToken, null, ct);

    public Task<MobileBuildingManagementResponse?> GetSuperAdminBuildingAsync(string accessToken, string buildingId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileBuildingManagementResponse>(HttpMethod.Get,
            $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}", accessToken, null, ct);

    public Task<object?> CreateSuperAdminFloorAsync(string accessToken, string buildingId, MobileSuperAdminFloorCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}/floors", accessToken, request, ct);

    public Task<object?> CreateSuperAdminApartmentAsync(string accessToken, string buildingId, MobileSuperAdminApartmentCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}/apartments", accessToken, request, ct);

    public Task<object?> UpdateSuperAdminApartmentAsync(string accessToken, string buildingId, string apartmentId, MobileSuperAdminApartmentUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Put,
            $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}/apartments/{Uri.EscapeDataString(apartmentId)}", accessToken, request, ct);
    public Task<MobileSuperAdminAccountsResponse?> GetSuperAdminAccountsAsync(
        string accessToken, string? search = null, string? role = null, string? status = null,
        int page = 1, int pageSize = 25, CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}" +
            (string.IsNullOrWhiteSpace(search) ? "" : $"&search={Uri.EscapeDataString(search)}") +
            (string.IsNullOrWhiteSpace(role) ? "" : $"&role={Uri.EscapeDataString(role)}") +
            (string.IsNullOrWhiteSpace(status) ? "" : $"&status={Uri.EscapeDataString(status)}");
        return SendAuthorizedJsonAsync<MobileSuperAdminAccountsResponse>(HttpMethod.Get,
            "api/v1/mobile/superadmin/accounts" + query, accessToken, null, ct);
    }

    public Task<MobileAccountMutationResponse?> SetSuperAdminManagedAccountStatusAsync(
        string accessToken, Guid accountId, MobileAccountStatusRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileAccountMutationResponse>(HttpMethod.Patch,
            $"api/v1/mobile/superadmin/accounts/{accountId:D}/status", accessToken, request, ct);

    public Task<MobileAccountMutationResponse?> ResetSuperAdminManagedAccountPinAsync(
        string accessToken, Guid accountId, MobileAccountPinResetRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileAccountMutationResponse>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/accounts/{accountId:D}/reset-pin", accessToken, request, ct);

    public Task<MobileManagedAdminsResponse?> GetSuperAdminManagedAdminsAsync(string accessToken, string? buildingId = null, CancellationToken ct = default)
    {
        var query = string.IsNullOrWhiteSpace(buildingId) ? "" : "?buildingId=" + Uri.EscapeDataString(buildingId);
        return SendAuthorizedJsonAsync<MobileManagedAdminsResponse>(HttpMethod.Get,
            "api/v1/mobile/superadmin/admins" + query, accessToken, null, ct);
    }

    public async Task<JsonElement?> GetPlatformPermissionCatalogAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/platform/permissions", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/platform/permissions", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public async Task<JsonElement?> GetPlatformAdminPermissionsAsync(
        string accessToken, Guid adminId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/platform/permissions/{adminId:D}";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public async Task<bool> SavePlatformAdminPermissionsAsync(
        string accessToken, Guid adminId, IReadOnlyCollection<string> permissions, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/platform/permissions/{adminId:D}";
        var body = new { permissions };
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAsync(refreshed);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public async Task<JsonElement?> ApplyPlatformPermissionTemplateAsync(
        string accessToken, Guid adminId, string template, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/platform/permissions/{adminId:D}/templates/{Uri.EscapeDataString(template)}";
        using var response = await SendAuthorizedAsync(HttpMethod.Post, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Post, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public Task<MobileManagedAdminMutationResponse?> CreateSuperAdminManagedAdminAsync(
        string accessToken, MobileManagedAdminCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileManagedAdminMutationResponse>(HttpMethod.Post,
            "api/v1/mobile/superadmin/admins", accessToken, request, ct);

    public Task<MobileManagedAdminMutationResponse?> UpdateSuperAdminManagedAdminAsync(
        string accessToken, Guid accountId, MobileManagedAdminUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileManagedAdminMutationResponse>(HttpMethod.Put,
            $"api/v1/mobile/superadmin/admins/{accountId:D}", accessToken, request, ct);

    public Task<MobileManagedAdminMutationResponse?> SetSuperAdminManagedAdminStatusAsync(
        string accessToken, Guid accountId, MobileManagedAdminStatusRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileManagedAdminMutationResponse>(HttpMethod.Patch,
            $"api/v1/mobile/superadmin/admins/{accountId:D}/status", accessToken, request, ct);

    public Task<MobileManagedAdminMutationResponse?> ChangeSuperAdminManagedAdminPinAsync(
        string accessToken, Guid accountId, MobileManagedAdminPinRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileManagedAdminMutationResponse>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/admins/{accountId:D}/change-pin", accessToken, request, ct);

    public async Task<bool> DeleteSuperAdminManagedAdminAsync(string accessToken, Guid accountId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/superadmin/admins/{accountId:D}";
        using var response = await SendAuthorizedAsync(HttpMethod.Delete, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAuthorizedAsync(HttpMethod.Delete, path, refreshed, ct);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public Task<MobileDemoRequestsResponse?> GetSuperAdminDemoRequestsAsync(string accessToken, byte? status = null, int page = 1, int pageSize = 25, CancellationToken ct = default)
    {
        var query = $"api/v1/mobile/superadmin/demo-requests?page={page}&pageSize={pageSize}" + (status.HasValue ? $"&status={status.Value}" : "");
        return SendAuthorizedJsonAsync<MobileDemoRequestsResponse>(HttpMethod.Get, query, accessToken, null, ct);
    }

    public Task<object?> UpdateSuperAdminDemoRequestStatusAsync(string accessToken, Guid id, MobileDemoRequestStatusRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Patch,
            $"api/v1/mobile/superadmin/demo-requests/{id:D}/status", accessToken, request, ct);
    public async Task<MobileSuperAdminOverviewResponse?> GetSuperAdminOverviewAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/overview", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/overview", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileSuperAdminOverviewResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileSuperAdminOverviewResponse>(cancellationToken: ct);
    }

    public async Task<MobileSuperAdminSubscriptionsResponse?> GetSuperAdminSubscriptionsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/subscriptions", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/subscriptions", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileSuperAdminSubscriptionsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileSuperAdminSubscriptionsResponse>(cancellationToken: ct);
    }

    public async Task<bool> MarkNotificationReadAsync(string accessToken, string notificationId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/notifications/{Uri.EscapeDataString(notificationId)}/read";
        using var response = await SendAuthorizedAsync(HttpMethod.Post, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAuthorizedAsync(HttpMethod.Post, path, refreshed, ct);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public async Task<int?> MarkAllNotificationsReadAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Post, "api/v1/mobile/notifications/read-all", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Post, "api/v1/mobile/notifications/read-all", refreshed, ct);
            if (!retry.IsSuccessStatusCode) return null;
            var retryResult = await retry.Content.ReadFromJsonAsync<MobileMarkAllReadResponse>(cancellationToken: ct);
            return retryResult?.MarkedCount;
        }
        if (!response.IsSuccessStatusCode) return null;
        var result = await response.Content.ReadFromJsonAsync<MobileMarkAllReadResponse>(cancellationToken: ct);
        return result?.MarkedCount;
    }

    public async Task<MobileResidentWalletResponse?> GetResidentWalletAsync(
        string accessToken, string? fromMonth = null, string? toMonth = null,
        string? type = null, string? status = null, int page = 1, int pageSize = 20,
        CancellationToken ct = default)
    {
        var query = new List<string> { $"page={Math.Max(1, page)}", $"pageSize={Math.Clamp(pageSize, 1, 100)}" };
        if (!string.IsNullOrWhiteSpace(fromMonth)) query.Add($"fromMonth={Uri.EscapeDataString(fromMonth)}");
        if (!string.IsNullOrWhiteSpace(toMonth)) query.Add($"toMonth={Uri.EscapeDataString(toMonth)}");
        if (!string.IsNullOrWhiteSpace(type)) query.Add($"type={Uri.EscapeDataString(type)}");
        if (!string.IsNullOrWhiteSpace(status)) query.Add($"status={Uri.EscapeDataString(status)}");
        var path = "api/v1/mobile/wallet?" + string.Join("&", query);
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileResidentWalletResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileResidentWalletResponse>(cancellationToken: ct);
    }

    public async Task<MobileAdminWalletResponse?> GetAdminWalletAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/wallet", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/wallet", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileAdminWalletResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileAdminWalletResponse>(cancellationToken: ct);
    }

    public async Task<MobileDepositCreatedResponse?> CreateDepositAsync(string accessToken, MobileDepositCreateRequest request, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/deposits") { Content = JsonContent.Create(request) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/deposits") { Content = JsonContent.Create(request) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDepositCreatedResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDepositCreatedResponse>(cancellationToken: ct);
    }

    public async Task<MobileInvoiceResponse?> IssueInvoiceAsync(string accessToken, string month, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/invoices/issue") { Content = JsonContent.Create(new MobileInvoiceIssueRequest(month)) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/invoices/issue") { Content = JsonContent.Create(new MobileInvoiceIssueRequest(month)) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileInvoiceResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileInvoiceResponse>(cancellationToken: ct);
    }

    public async Task<byte[]?> DownloadInvoicePdfAsync(string accessToken, string month, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/invoices/{Uri.EscapeDataString(month)}/pdf";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadAsByteArrayAsync(ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public async Task<bool> UploadDepositReceiptAsync(
        string accessToken, string depositId, Stream image, string fileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await image.CopyToAsync(buffer, ct);
        if (buffer.Length <= 0 || buffer.Length > 12 * 1024 * 1024) return false;
        var imageBytes = buffer.ToArray();
        var path = $"api/v1/mobile/deposits/{Uri.EscapeDataString(depositId)}/receipt";
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            var content = new MultipartFormDataContent();
            content.Add(new ByteArrayContent(imageBytes), "receipt", Path.GetFileName(fileName));
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = content };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return true;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<MobileDownloadedFile?> DownloadDepositReceiptAsync(
        string accessToken, string depositId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/deposits/{Uri.EscapeDataString(depositId)}/receipt";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
    }

    public async Task<MobilePollsResponse?> GetPollsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/polls", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/polls", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobilePollsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobilePollsResponse>(cancellationToken: ct);
    }

    public async Task<bool> VoteAsync(string accessToken, string pollId, string optionId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/polls/{Uri.EscapeDataString(pollId)}/vote";
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobilePollVoteRequest(optionId)) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobilePollVoteRequest(optionId)) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return true;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<MobilePollDto?> CreatePollAsync(
        string accessToken, MobilePollCreateRequest request, CancellationToken ct = default)
    {
        using var message = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/polls") { Content = JsonContent.Create(request) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/polls") { Content = JsonContent.Create(request) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobilePollDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobilePollDto>(cancellationToken: ct);
    }

    public async Task<bool> SetPollClosedAsync(string accessToken, string pollId, bool closed, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/polls/{Uri.EscapeDataString(pollId)}/status";
        using var message = new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(new MobilePollStatusRequest(closed)) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Patch, path) { Content = JsonContent.Create(new MobilePollStatusRequest(closed)) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return true;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public Task<object?> DeletePollAsync(string accessToken, string pollId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Delete,
            $"api/v1/mobile/polls/{Uri.EscapeDataString(pollId)}", accessToken, null, ct);

    public async Task<bool> CancelDepositAsync(string accessToken, string depositId, string reason, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/deposits/{Uri.EscapeDataString(depositId)}/cancel";
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobileDepositCancelRequest(reason)) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobileDepositCancelRequest(reason)) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return true;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public async Task<MobileDepositHistoryResponse?> GetDepositHistoryAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/deposits/history", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/deposits/history", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDepositHistoryResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDepositHistoryResponse>(cancellationToken: ct);
    }

    public async Task<MobileDepositReverseResponse?> ReverseDepositAsync(string accessToken, string depositId, string reason, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/deposits/{Uri.EscapeDataString(depositId)}/reverse";
        using var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobileDepositReverseRequest(reason)) };
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await http.SendAsync(message, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retryMessage = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(new MobileDepositReverseRequest(reason)) };
            retryMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", refreshed);
            using var retry = await http.SendAsync(retryMessage, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDepositReverseResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDepositReverseResponse>(cancellationToken: ct);
    }
    public async Task<MobilePendingDepositsResponse?> GetPendingDepositsAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/deposits/pending", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/deposits/pending", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobilePendingDepositsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobilePendingDepositsResponse>(cancellationToken: ct);
    }

    public async Task<MobileDepositConfirmResponse?> ConfirmDepositAsync(string accessToken, string depositId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/deposits/{Uri.EscapeDataString(depositId)}/confirm";
        using var response = await SendAuthorizedAsync(HttpMethod.Post, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Post, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDepositConfirmResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDepositConfirmResponse>(cancellationToken: ct);
    }

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/v1/mobile/auth/logout", new MobileLogoutRequest(refreshToken), ct);
        response.EnsureSuccessStatusCode();
    }

    public Task<MobileResidentHomeSummaryResponse?> GetResidentHomeSummaryAsync(string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileResidentHomeSummaryResponse>(HttpMethod.Get,
            "api/v1/mobile/resident/home-summary", accessToken, null, ct);

    public Task<MobileResidentsResponse?> GetManagedResidentsAsync(string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileResidentsResponse>(HttpMethod.Get, "api/v1/mobile/admin/residents", accessToken, null, ct);

    public Task<MobileResidentManagementDto?> CreateManagedResidentAsync(string accessToken, MobileResidentCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileResidentManagementDto>(HttpMethod.Post, "api/v1/mobile/admin/residents", accessToken, request, ct);

    public Task<MobileResidentManagementDto?> UpdateManagedResidentAsync(string accessToken, string id, MobileResidentUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileResidentManagementDto>(HttpMethod.Put, $"api/v1/mobile/admin/residents/{Uri.EscapeDataString(id)}", accessToken, request, ct);

    public Task<object?> MoveManagedResidentAsync(string accessToken, string id, MobileResidentMoveRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, $"api/v1/mobile/admin/residents/{Uri.EscapeDataString(id)}/move", accessToken, request, ct);

    public Task<MobileResidentManagementDto?> SetManagedResidentStatusAsync(string accessToken, string id, MobileResidentStatusRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileResidentManagementDto>(HttpMethod.Patch, $"api/v1/mobile/admin/residents/{Uri.EscapeDataString(id)}/status", accessToken, request, ct);
    public Task<IReadOnlyList<MobileQrApartmentOption>?> GetQrApartmentsAsync(string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<IReadOnlyList<MobileQrApartmentOption>>(HttpMethod.Get,
            "api/v1/mobile/qr/apartments", accessToken, null, ct);

    public async Task<byte[]?> DownloadApartmentBadgeAsync(string accessToken, string? apartmentId = null, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/qr/apartment-badge" +
            (string.IsNullOrWhiteSpace(apartmentId) ? "" : "?apartmentId=" + Uri.EscapeDataString(apartmentId));
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadAsByteArrayAsync(ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }

    public Task<MobileQrAccessLinkResponse?> CreateQrAccessLinkAsync(
        string accessToken, MobileQrAccessLinkRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileQrAccessLinkResponse>(HttpMethod.Post,
            "api/v1/mobile/qr/access-link", accessToken, request, ct);

    public Task<MobileFinancePageResponse?> GetFinanceExpensesAsync(string accessToken, string? month = null, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinancePageResponse>(HttpMethod.Get,
            "api/v1/mobile/finance/expenses" + (string.IsNullOrWhiteSpace(month) ? "" : "?month=" + Uri.EscapeDataString(month)), accessToken, null, ct);

    public Task<MobileFinanceRecordMutationResponse?> CreateFinanceExpenseAsync(string accessToken, MobileFinanceRecordCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinanceRecordMutationResponse>(HttpMethod.Post, "api/v1/mobile/finance/expenses", accessToken, request, ct);

    public Task<MobileFinanceRecordMutationResponse?> ReverseFinanceExpenseAsync(string accessToken, string id, MobileFinanceRecordReverseRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinanceRecordMutationResponse>(HttpMethod.Post, $"api/v1/mobile/finance/expenses/{Uri.EscapeDataString(id)}/reverse", accessToken, request, ct);

    public Task<MobileFinancePageResponse?> GetFinanceRevenuesAsync(string accessToken, string? month = null, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinancePageResponse>(HttpMethod.Get,
            "api/v1/mobile/finance/revenues" + (string.IsNullOrWhiteSpace(month) ? "" : "?month=" + Uri.EscapeDataString(month)), accessToken, null, ct);

    public Task<MobileFinanceRecordMutationResponse?> CreateFinanceRevenueAsync(string accessToken, MobileFinanceRecordCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinanceRecordMutationResponse>(HttpMethod.Post, "api/v1/mobile/finance/revenues", accessToken, request, ct);

    public Task<MobileFinanceRecordMutationResponse?> ReverseFinanceRevenueAsync(string accessToken, string id, MobileFinanceRecordReverseRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileFinanceRecordMutationResponse>(HttpMethod.Post, $"api/v1/mobile/finance/revenues/{Uri.EscapeDataString(id)}/reverse", accessToken, request, ct);

    public async Task<System.Text.Json.JsonDocument?> GetFinancialReportAsync(string accessToken, string range = "6m", CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/reports/financial?range={Uri.EscapeDataString(range)}";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            await using var retryStream = await retry.Content.ReadAsStreamAsync(ct);
            return await System.Text.Json.JsonDocument.ParseAsync(retryStream, cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        return await System.Text.Json.JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    public async Task<MobileDownloadedFile?> DownloadFinancialReportCsvAsync(string accessToken, string range = "6m", CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/reports/financial/export.csv?range={Uri.EscapeDataString(range)}";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "text/csv");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "text/csv");
    }

    public Task<JsonElement?> SubmitResidentPhoneCorrectionAsync(
        string accessToken, string requestedPhone, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/resident/phone-correction",
            accessToken, new { requestedPhone }, ct);

    public async Task<JsonElement?> GetPhoneCorrectionQueueAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/admin/phone-corrections";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public Task<JsonElement?> ReviewPhoneCorrectionAsync(
        string accessToken, Guid requestId, bool approve, string reason, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post,
            $"api/v1/mobile/admin/phone-corrections/{requestId:D}/review", accessToken,
            new { approve, reason }, ct);

    public async Task<bool> ReorderFinanceCategoriesAsync(
        string accessToken, bool isExpense, IReadOnlyList<string> ids, CancellationToken ct = default)
    {
        var body = new { isExpense, ids };
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "api/v1/mobile/finance/categories/order")
            {
                Content = JsonContent.Create(body)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAsync(refreshed);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public async Task<JsonElement?> GetFinanceCategoriesAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/finance/categories";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public Task<JsonElement?> CreateFinanceCategoryAsync(
        string accessToken, bool isExpense, string name, string? color, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/finance/categories", accessToken,
            new { isExpense, name, color, active = true }, ct);

    public async Task<bool> UpdateFinanceCategoryAsync(
        string accessToken, string id, bool isExpense, string name, string? color, bool active, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/finance/categories/{Uri.EscapeDataString(id)}";
        var body = new { isExpense, name, color, active };
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, path) { Content = JsonContent.Create(body) };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAsync(refreshed);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public async Task<bool> DeleteFinanceCategoryAsync(
        string accessToken, string id, bool isExpense, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/finance/categories/{Uri.EscapeDataString(id)}?isExpense={isExpense.ToString().ToLowerInvariant()}";
        using var response = await SendAuthorizedAsync(HttpMethod.Delete, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAuthorizedAsync(HttpMethod.Delete, path, refreshed, ct);
            return retry.IsSuccessStatusCode;
        }
        return response.IsSuccessStatusCode;
    }

    public async Task<JsonElement?> GetLanguageAdminPageAsync(
        string accessToken, string? culture = null, string? category = null, string? search = null,
        bool missingOnly = false, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(culture)) query.Add("culture=" + Uri.EscapeDataString(culture));
        if (!string.IsNullOrWhiteSpace(category)) query.Add("category=" + Uri.EscapeDataString(category));
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search));
        query.Add("missingOnly=" + missingOnly.ToString().ToLowerInvariant());
        var path = "api/v1/mobile/platform/languages?" + string.Join("&", query);
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public Task<JsonElement?> SavePlatformLanguageAsync(
        string accessToken, object request, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/languages", accessToken, request, ct);

    public Task<JsonElement?> SavePlatformTranslationAsync(
        string accessToken, object request, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/translations", accessToken, request, ct);

    public Task<JsonElement?> ScanPlatformTranslationsAsync(string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/translations/scan", accessToken, new { }, ct);

    public async Task<MobileDownloadedFile?> DownloadTranslationFileAsync(
        string accessToken, bool excelTemplate, CancellationToken ct = default)
    {
        var path = excelTemplate
            ? "api/v1/mobile/platform/translations/template.xlsx"
            : "api/v1/mobile/platform/translations/export.csv";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/octet-stream");
    }

    public async Task<JsonElement?> PreviewTranslationWorkbookAsync(
        string accessToken, string fileName, byte[] bytes, CancellationToken ct = default)
    {
        if (bytes.Length is <= 0 or > 5 * 1024 * 1024 ||
            !string.Equals(Path.GetExtension(fileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose an XLSX workbook no larger than 5 MB.", nameof(bytes));

        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var form = new MultipartFormDataContent();
            using var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            form.Add(file, "file", Path.GetFileName(fileName));
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/translations/import/preview.xlsx")
            {
                Content = form
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public async Task<JsonElement?> ConfirmTranslationWorkbookImportAsync(
        string accessToken, string fileName, byte[] bytes, string expectedSha256, CancellationToken ct = default)
    {
        if (bytes.Length is <= 0 or > 5 * 1024 * 1024 || string.IsNullOrWhiteSpace(expectedSha256) || expectedSha256.Length != 64)
            throw new ArgumentException("The workbook confirmation is invalid.", nameof(bytes));

        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var form = new MultipartFormDataContent();
            using var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
            form.Add(file, "file", Path.GetFileName(fileName));
            form.Add(new StringContent(expectedSha256), "expectedSha256");
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/translations/import/confirm.xlsx")
            {
                Content = form
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    private async Task<JsonElement?> SendAuthorizedJsonElementAsync(
        HttpMethod method, string path, string accessToken, object? body, CancellationToken ct)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            var cultureName = CultureInfo.CurrentUICulture.Name;
            if (!string.IsNullOrWhiteSpace(cultureName))
                request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(cultureName));
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(
                await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }

        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    private async Task<T?> SendAuthorizedJsonAsync<T>(HttpMethod method, string path, string accessToken, object? body, CancellationToken ct)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(method, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (body is not null) request.Content = JsonContent.Create(body);
            var cultureName = CultureInfo.CurrentUICulture.Name;
            if (!string.IsNullOrWhiteSpace(cultureName)) request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(cultureName));
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return default;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<T>(cancellationToken: ct);
    }

    public async Task<JsonElement?> GetBackupInventoryAsync(string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/platform/backups", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/platform/backups", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            using var document = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return document.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var result = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return result.RootElement.Clone();
    }

    public async Task<MobileDownloadedFile?> CreateFullBackupAsync(string accessToken, IReadOnlyList<string> collections, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/backups/create")
            {
                Content = JsonContent.Create(new { collections })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }
        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "application/zip");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/zip");
    }

    public async Task<MobileDownloadedFile?> DownloadBackupAsync(string accessToken, string fileName, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/platform/backups/" + Uri.EscapeDataString(fileName) + "/download";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "application/zip");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/zip");
    }

    public async Task<bool> DeleteBackupAsync(string accessToken, string fileName, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/platform/backups/" + Uri.EscapeDataString(fileName);
        using var response = await SendAuthorizedAsync(HttpMethod.Delete, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return false;
            using var retry = await SendAuthorizedAsync(HttpMethod.Delete, path, refreshed, ct);
            return retry.IsSuccessStatusCode || retry.StatusCode == System.Net.HttpStatusCode.NoContent;
        }
        return response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.NoContent;
    }

    public async Task SaveBackupScheduleAsync(string accessToken, JsonElement schedule, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, "api/v1/mobile/platform/backups/schedule")
            {
                Content = JsonContent.Create(schedule)
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task RunScheduledBackupNowAsync(string accessToken, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/backups/schedule/run")
            {
                Content = JsonContent.Create(new { })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return;
        }
        response.EnsureSuccessStatusCode();
    }

    public async Task<JsonElement?> PreviewBackupRestoreAsync(
        string accessToken, string fileName, byte[] bytes, CancellationToken ct = default)
    {
        if (bytes.Length is <= 0 or > 100 * 1024 * 1024 ||
            !string.Equals(Path.GetExtension(fileName), ".zip", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a ZIP backup no larger than 100 MB.", nameof(bytes));

        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var form = new MultipartFormDataContent();
            using var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
            form.Add(file, "backupFile", Path.GetFileName(fileName));
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/backups/restore/preview")
            {
                Content = form
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    public async Task<JsonElement?> ExecuteBackupRestoreAsync(
        string accessToken, string restoreSessionId, IReadOnlyList<string> collections, bool overwrite,
        CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/platform/backups/restore/execute")
            {
                Content = JsonContent.Create(new { restoreSessionId, collections, overwrite })
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(request, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            using var retryDocument = await JsonDocument.ParseAsync(await retry.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return retryDocument.RootElement.Clone();
        }
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
        return document.RootElement.Clone();
    }

    private async Task<string?> RefreshStoredSessionAsync(CancellationToken ct)
    {
        var refresh = await MobileSessionStorage.GetRefreshTokenAsync();
        if (string.IsNullOrWhiteSpace(refresh)) return null;
        var device = await MobileSessionStorage.GetDeviceIdAsync();
        var rotated = await RefreshAsync(refresh, device, ct);
        if (rotated is null)
        {
            await MobileSessionStorage.ClearAsync();
            return null;
        }
        await MobileSessionStorage.SaveTokensAsync(rotated.AccessToken, rotated.RefreshToken);
        return rotated.AccessToken;
    }

    private async Task<HttpResponseMessage> SendAuthorizedAsync(
        HttpMethod method, string path, string accessToken, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        var cultureName = CultureInfo.CurrentUICulture.Name;
        if (!string.IsNullOrWhiteSpace(cultureName))
            request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(cultureName));
        return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
    }
}

public sealed class MobileApiException(int statusCode, string title, string? detail, string? validationMessage, string? traceId)
    : Exception(title)
{
    public int StatusCode { get; } = statusCode;
    public string Title { get; } = title;
    public string? Detail { get; } = detail;
    public string? ValidationMessage { get; } = validationMessage;
    public string? TraceId { get; } = traceId;

    public static MobileApiException FromResponse(int statusCode, string body)
    {
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(body);
            var root = document.RootElement;
            string? Read(string name) => root.TryGetProperty(name, out var value) && value.ValueKind == System.Text.Json.JsonValueKind.String
                ? value.GetString() : null;
            string? validation = null;
            if (root.TryGetProperty("errors", out var errors) && errors.ValueKind == System.Text.Json.JsonValueKind.Object)
            {
                foreach (var item in errors.EnumerateObject())
                {
                    if (item.Value.ValueKind == System.Text.Json.JsonValueKind.Array && item.Value.GetArrayLength() > 0)
                    {
                        validation = item.Value[0].GetString();
                        break;
                    }
                }
            }
            return new MobileApiException(statusCode, Read("title") ?? "Request failed", Read("detail"), validation, Read("traceId"));
        }
        catch (System.Text.Json.JsonException)
        {
            return new MobileApiException(statusCode, "Request failed", null, null, null);
        }
    }
}
public sealed record MobileDownloadedFile(byte[] Bytes, string ContentType);

public static class MobileSessionStorage
{
    private const string AccessKey = "bm.mobile.access";
    private const string RefreshKey = "bm.mobile.refresh";

    public static Task SaveAsync(MobileLoginResponse response) =>
        SaveTokensAsync(response.AccessToken, response.RefreshToken);

    public static Task SaveTokensAsync(string accessToken, string refreshToken) => Task.WhenAll(
        SecureStorage.Default.SetAsync(AccessKey, accessToken),
        SecureStorage.Default.SetAsync(RefreshKey, refreshToken));

    public static Task<string?> GetAccessTokenAsync() => SecureStorage.Default.GetAsync(AccessKey);
    public static Task<string?> GetRefreshTokenAsync() => SecureStorage.Default.GetAsync(RefreshKey);

    // A device identifier is not secret. Keep it in Preferences so a stale Android Keystore
    // entry cannot prevent the login request from being created.
    public static Task<string> GetDeviceIdAsync()
    {
        const string preferenceKey = "bm.mobile.device.preference";
        var id = Preferences.Default.Get(preferenceKey, string.Empty);
        if (!string.IsNullOrWhiteSpace(id)) return Task.FromResult(id);

        id = Guid.NewGuid().ToString("N");
        Preferences.Default.Set(preferenceKey, id);
        return Task.FromResult(id);
    }

    public static async Task ClearAsync()
    {
        SecureStorage.Default.Remove(AccessKey);
        SecureStorage.Default.Remove(RefreshKey);
        await MobileOfflineCache.ClearAllAsync();
    }
}
