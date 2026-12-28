using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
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

    public async Task<MobileSaasPaymentsResponse?> GetSaasPaymentsAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/superadmin/payments";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileSaasPaymentsResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileSaasPaymentsResponse>(cancellationToken: ct);
    }

    public async Task<bool> ReviewSaasPaymentAsync(
        string accessToken, Guid paymentId, MobileSaasPaymentReviewRequest request, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/superadmin/payments/{paymentId:D}/review";
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            var message = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(request) };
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

    public async Task<MobileDownloadedFile?> DownloadSaasPaymentProofAsync(
        string accessToken, Guid paymentId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/superadmin/payments/{paymentId:D}/proof";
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

    public async Task<IReadOnlyList<MobileSaasPlanDto>?> GetSaasPlansAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/superadmin/plans";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<List<MobileSaasPlanDto>>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<MobileSaasPlanDto>>(cancellationToken: ct);
    }

    public Task<object?> ToggleSaasPlanAsync(string accessToken, Guid planId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/plans/{planId:D}/toggle", accessToken, null, ct);

    public async Task<IReadOnlyList<MobilePlanFeatureDto>?> GetPlanFeatureCatalogAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/superadmin/plans/features";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<List<MobilePlanFeatureDto>>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<List<MobilePlanFeatureDto>>(cancellationToken: ct);
    }

    public Task<object?> CreateSaasPlanAsync(string accessToken, MobilePlanCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, "api/v1/mobile/superadmin/plans", accessToken, request, ct);

    public Task<object?> UpdateSuperAdminBuildingAsync(
        string accessToken, string buildingId, MobileSuperAdminBuildingUpdateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Put,
            $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}", accessToken, request, ct);

    public async Task<bool> DeleteSuperAdminBuildingAsync(string accessToken, string buildingId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/superadmin/buildings/{Uri.EscapeDataString(buildingId)}";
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

    public Task<object?> ExtendTenantSubscriptionAsync(
        string accessToken, Guid tenantId, MobileTenantExtendRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/tenants/{tenantId:D}/extend", accessToken, request, ct);

    public Task<object?> SetTenantStatusAsync(
        string accessToken, Guid tenantId, MobileTenantStatusRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/superadmin/tenants/{tenantId:D}/status", accessToken, request, ct);

    public async Task<MobileAuditPageResponse?> GetAuditPageAsync(
        string accessToken, string? action, string? severity, int page, int pageSize,
        CancellationToken ct = default)
    {
        var query = $"?page={page}&pageSize={pageSize}"
            + (string.IsNullOrWhiteSpace(action) ? "" : "&action=" + Uri.EscapeDataString(action))
            + (string.IsNullOrWhiteSpace(severity) ? "" : "&severity=" + Uri.EscapeDataString(severity));
        using var response = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/audit" + query, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, "api/v1/mobile/superadmin/audit" + query, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileAuditPageResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileAuditPageResponse>(cancellationToken: ct);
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

    public Task<MobileTenantProvisionOptionsResponse?> GetTenantProvisionOptionsAsync(
        string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileTenantProvisionOptionsResponse>(HttpMethod.Get,
            "api/v1/mobile/superadmin/tenant-provisioning/options", accessToken, null, ct);

    public Task<MobileTenantProvisionResponse?> ProvisionTenantAsync(
        string accessToken, MobileTenantProvisionRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileTenantProvisionResponse>(HttpMethod.Post,
            "api/v1/mobile/superadmin/tenant-provisioning", accessToken, request, ct);

    public Task<JsonElement?> SavePlatformLanguageAsync(
        string accessToken, object request, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/languages", accessToken, request, ct);

    public Task<JsonElement?> SavePlatformTranslationAsync(
        string accessToken, object request, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/translations", accessToken, request, ct);

    public Task<JsonElement?> ScanPlatformTranslationsAsync(string accessToken, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/platform/translations/scan", accessToken, new { }, ct);
}
