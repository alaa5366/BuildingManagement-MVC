using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{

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

    public Task<MobileMaintenanceDto?> CreateMaintenanceRecordAsync(string accessToken, MobileMaintenanceRecordRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileMaintenanceDto>(HttpMethod.Post, "api/v1/mobile/maintenance/records", accessToken, request, ct);

    public Task<MobileMaintenanceDto?> UpdateMaintenanceRecordAsync(string accessToken, string requestId, MobileMaintenanceRecordRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileMaintenanceDto>(HttpMethod.Put,
            $"api/v1/mobile/maintenance/{Uri.EscapeDataString(requestId)}/record", accessToken, request, ct);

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

    // ---------- Invoices ----------

    public async Task<MobileInvoicesPageResponse?> GetInvoicesAsync(
        string accessToken, string? aptId = null, string? month = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(aptId)) query.Add("aptId=" + Uri.EscapeDataString(aptId));
        if (!string.IsNullOrWhiteSpace(month)) query.Add("month=" + Uri.EscapeDataString(month));
        var path = "api/v1/mobile/invoices" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileInvoicesPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileInvoicesPageResponse>(cancellationToken: ct);
    }

    public async Task<MobileDownloadedFile?> DownloadInvoiceAsync(
        string accessToken, string invoiceNo, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/invoices/{Uri.EscapeDataString(invoiceNo)}/download";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "application/pdf");
        }
        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "application/pdf");
    }

    // ---------- Financial Periods ----------

    public async Task<MobileFinancialPeriodsPageResponse?> GetFinancialPeriodsAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/financial-periods", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/financial-periods", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileFinancialPeriodsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileFinancialPeriodsPageResponse>(cancellationToken: ct);
    }

    public async Task<bool> CloseFinancialPeriodAsync(
        string accessToken, string periodId, string? month = null, string? reason = null, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/financial-periods/close")
            {
                Content = JsonContent.Create(new { periodId, month, reason })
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

    // ---------- Admin management ----------

    public async Task<MobileAdminsPageResponse?> GetAdminsAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/admins", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/admins", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileAdminsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileAdminsPageResponse>(cancellationToken: ct);
    }

    public async Task<bool> UpdateAdminAsync(
        string accessToken, string adminId, bool isActive, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Patch, $"api/v1/mobile/admins/{Uri.EscapeDataString(adminId)}/status")
            {
                Content = JsonContent.Create(new { isActive })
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

    // ---------- Permissions ----------

    public async Task<MobilePermissionsPageResponse?> GetPermissionsAsync(
        string accessToken, string adminId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/admins/{Uri.EscapeDataString(adminId)}/permissions";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobilePermissionsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobilePermissionsPageResponse>(cancellationToken: ct);
    }

    public async Task<bool> TogglePermissionAsync(
        string accessToken, string adminId, string permission, bool enabled, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/v1/mobile/admins/{Uri.EscapeDataString(adminId)}/permissions/toggle")
            {
                Content = JsonContent.Create(new { adminId, permission, enabled })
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

    // ---------- Identity governance ----------

    public async Task<MobileIdentityPageResponse?> GetIdentityPageAsync(
        string accessToken, string? search = null, CancellationToken ct = default)
    {
        var query = new List<string>();
        if (!string.IsNullOrWhiteSpace(search)) query.Add("q=" + Uri.EscapeDataString(search));
        var path = "api/v1/mobile/identity" + (query.Count > 0 ? "?" + string.Join("&", query) : "");
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileIdentityPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileIdentityPageResponse>(cancellationToken: ct);
    }

    public async Task<bool> SetPersonArchivedAsync(
        string accessToken, string personId, bool archived, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"api/v1/mobile/identity/person/{Uri.EscapeDataString(personId)}/archive")
            {
                Content = JsonContent.Create(new { archived })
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

    public async Task<bool> CreateIdentityPersonAsync(string accessToken, MobileIdentityPersonMutationRequest request, CancellationToken ct = default)
        => await SendIdentityMutationAsync(HttpMethod.Post, "api/v1/mobile/identity/person", accessToken, request, ct);

    public async Task<bool> UpdateIdentityPersonAsync(string accessToken, string personId, MobileIdentityPersonMutationRequest request, CancellationToken ct = default)
        => await SendIdentityMutationAsync(HttpMethod.Put, $"api/v1/mobile/identity/person/{Uri.EscapeDataString(personId)}", accessToken, request, ct);

    public Task<bool> CreatePendingIdentityAccountAsync(string accessToken, Guid personId, CancellationToken ct = default) =>
        SendIdentityMutationAsync(HttpMethod.Post, $"api/v1/mobile/identity/person/{personId:D}/pending-account", accessToken, new { }, ct);

    public Task<bool> CreateIdentityOccupancyAsync(string accessToken, MobileIdentityOccupancyMutationRequest request, CancellationToken ct = default) =>
        SendIdentityMutationAsync(HttpMethod.Post, "api/v1/mobile/identity/occupancy", accessToken, request, ct);

    public Task<bool> EndIdentityOccupancyAsync(string accessToken, Guid occupancyId, DateTime validToUtc, CancellationToken ct = default) =>
        SendIdentityMutationAsync(HttpMethod.Post, $"api/v1/mobile/identity/occupancy/{occupancyId:D}/end",
            accessToken, new MobileIdentityEndOccupancyRequest(validToUtc), ct);

    public Task<bool> GrantIdentityRoleAsync(string accessToken, MobileIdentityRoleMutationRequest request, CancellationToken ct = default) =>
        SendIdentityMutationAsync(HttpMethod.Post, "api/v1/mobile/identity/role", accessToken, request, ct);

    public Task<bool> RevokeIdentityRoleAsync(string accessToken, Guid assignmentId, string reason, CancellationToken ct = default) =>
        SendIdentityMutationAsync(HttpMethod.Post, $"api/v1/mobile/identity/role/{assignmentId:D}/revoke",
            accessToken, new MobileIdentityRevokeRoleRequest(reason), ct);

    private async Task<bool> SendIdentityMutationAsync(HttpMethod method, string path, string accessToken, object body, CancellationToken ct)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var message = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return await http.SendAsync(message, ct);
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

    // ---------- Resident provisioning ----------

    public async Task<MobileProvisioningReportDto?> GetProvisioningReportAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/provisioning/report", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/provisioning/report", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileProvisioningReportDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileProvisioningReportDto>(cancellationToken: ct);
    }

    public async Task<MobileProvisioningResultDto?> ProvisionBatchAsync(
        string accessToken, int batchSize = 25, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedPostJsonAsync(accessToken, "api/v1/mobile/provisioning/batch",
            new { batchSize }, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedPostJsonAsync(refreshed, "api/v1/mobile/provisioning/batch",
                new { batchSize }, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileProvisioningResultDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileProvisioningResultDto>(cancellationToken: ct);
    }

    private async Task<HttpResponseMessage> SendAuthorizedPostJsonAsync(
        string accessToken, string path, object body, CancellationToken ct = default)
    {
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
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
            if (refreshed is null) throw new UnauthorizedAccessException("The mobile session has expired.");
            using var retry = await SendAsync(refreshed);
            return retry;
        }
        return response;
    }

    // ---------- System health ----------

    public async Task<MobileHealthPageResponse?> GetSystemHealthAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/system/health", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/system/health", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileHealthPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileHealthPageResponse>(cancellationToken: ct);
    }

    // ---------- Application logs ----------

    public async Task<MobileLogsPageResponse?> GetApplicationLogsAsync(
        string accessToken, int page = 1, int pageSize = 50, string? level = null,
        string? search = null, CancellationToken ct = default)
    {
        var query = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"pageSize={Math.Clamp(pageSize, 10, 100)}"
        };
        if (!string.IsNullOrWhiteSpace(level)) query.Add("level=" + Uri.EscapeDataString(level.Trim()));
        if (!string.IsNullOrWhiteSpace(search)) query.Add("search=" + Uri.EscapeDataString(search.Trim()));
        var path = "api/v1/mobile/logs?" + string.Join("&", query);
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileLogsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileLogsPageResponse>(cancellationToken: ct);
    }

    // ---------- Presence ----------

    public async Task<MobilePresencePageResponse?> GetPresenceAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/presence", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/presence", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobilePresencePageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobilePresencePageResponse>(cancellationToken: ct);
    }

    // ---------- DVR ----------

    public async Task<MobileDvrsPageResponse?> GetDvrsAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/dvrs", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/dvrs", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileDvrsPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileDvrsPageResponse>(cancellationToken: ct);
    }

    // ---------- Help ----------

    public async Task<MobileHelpPageResponse?> GetHelpTopicsAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/help/topics", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/help/topics", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileHelpPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileHelpPageResponse>(cancellationToken: ct);
    }

    // ---------- WhatsApp ----------

    public async Task<MobileWhatsAppPageResponse?> GetWhatsAppTemplatesAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/whatsapp/templates", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/whatsapp/templates", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileWhatsAppPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileWhatsAppPageResponse>(cancellationToken: ct);
    }

    // ---------- QR Access ----------

    public async Task<MobileQrAccessPageResponse?> GetQrAccessLinksAsync(
        string accessToken, CancellationToken ct = default)
    {
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/qr/access-links", accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/qr/access-links", refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileQrAccessPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileQrAccessPageResponse>(cancellationToken: ct);
    }
}
