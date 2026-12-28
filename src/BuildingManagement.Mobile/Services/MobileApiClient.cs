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
    public Task<object?> CreateAdminFloorAsync(string accessToken, MobileSuperAdminFloorCreateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, "api/v1/mobile/building-management/floors", accessToken, request, ct);

    public Task<object?> DeleteAdminApartmentAsync(string accessToken, string apartmentId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Delete,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}", accessToken, null, ct);

    public Task<object?> RestoreAdminApartmentAsync(string accessToken, string apartmentId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/restore", accessToken, null, ct);

    public Task<object?> DeleteAdminFloorAsync(string accessToken, string floorId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Delete,
            $"api/v1/mobile/building-management/floors/{Uri.EscapeDataString(floorId)}", accessToken, null, ct);

    public Task<object?> RestoreAdminFloorAsync(string accessToken, string floorId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post,
            $"api/v1/mobile/building-management/floors/{Uri.EscapeDataString(floorId)}/restore", accessToken, null, ct);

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

    public async Task LogoutAsync(string refreshToken, CancellationToken ct = default)
    {
        using var response = await http.PostAsJsonAsync("api/v1/mobile/auth/logout", new MobileLogoutRequest(refreshToken), ct);
        response.EnsureSuccessStatusCode();
    }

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
    public async Task<MobileIdentityPageResponse?> GetIdentityGovernanceAsync(string accessToken, string? query = null, CancellationToken ct = default)
    {
        var path = "api/v1/mobile/identity";
        if (!string.IsNullOrWhiteSpace(query)) path += "?q=" + Uri.EscapeDataString(query.Trim());
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileIdentityPageResponse>(cancellationToken: ct);
    }

    public Task<object?> CreateIdentityPersonAsync(string accessToken, MobileIdentityPersonMutationRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, "api/v1/mobile/identity/person", accessToken, request, ct);

    public Task<object?> UpdateIdentityPersonAsync(string accessToken, Guid personId, MobileIdentityPersonMutationRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Put, $"api/v1/mobile/identity/person/{personId:D}", accessToken, request, ct);

    public Task<object?> SetIdentityArchivedAsync(string accessToken, Guid personId, bool archived, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, $"api/v1/mobile/identity/person/{personId:D}/archive",
            accessToken, new MobileIdentityArchiveRequest(archived), ct);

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
