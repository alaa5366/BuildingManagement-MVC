using System.Globalization;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{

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
}
