using System.Net.Http.Headers;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public async Task<MobileTenantBillingSummaryDto?> GetTenantBillingAsync(string accessToken, CancellationToken ct = default)
    {
        const string path = "api/v1/mobile/tenant-billing";
        using var response = await SendAuthorizedAsync(HttpMethod.Get, path, accessToken, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, path, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileTenantBillingSummaryDto>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileTenantBillingSummaryDto>(cancellationToken: ct);
    }

    public async Task<bool> SubmitTenantPaymentAsync(
        string accessToken, string billingCycle, string method, string? externalReference,
        Stream proof, string fileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await proof.CopyToAsync(buffer, ct);
        if (buffer.Length <= 0 || buffer.Length > 10 * 1024 * 1024) return false;
        var proofBytes = buffer.ToArray();
        async Task<HttpResponseMessage> SendAsync(string token)
        {
            var content = new MultipartFormDataContent();
            content.Add(new StringContent(billingCycle), "billingCycle");
            content.Add(new StringContent(method), "method");
            content.Add(new StringContent(externalReference ?? ""), "externalReference");
            var fileContent = new ByteArrayContent(proofBytes);
            fileContent.Headers.ContentType = new MediaTypeHeaderValue(GuessProofContentType(fileName));
            content.Add(fileContent, "proof", Path.GetFileName(fileName));
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/tenant-billing/payments")
            {
                Content = content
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
            retry.EnsureSuccessStatusCode();
            return true;
        }
        response.EnsureSuccessStatusCode();
        return true;
    }

    public Task<object?> StartTenantSubscriptionAsync(
        string accessToken, MobileTenantSubscriptionStartRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<object>(HttpMethod.Post, "api/v1/mobile/tenant-billing/start", accessToken, request, ct);

    public async Task<MobileDownloadedFile?> DownloadTenantProofAsync(string accessToken, Guid proofId, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/tenant-billing/proofs/{proofId:D}";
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

    private static string GuessProofContentType(string fileName) =>
        Path.GetExtension(fileName).ToLowerInvariant() switch
        {
            ".png" => "image/png",
            ".pdf" => "application/pdf",
            ".jpg" or ".jpeg" => "image/jpeg",
            _ => "application/octet-stream"
        };
}
