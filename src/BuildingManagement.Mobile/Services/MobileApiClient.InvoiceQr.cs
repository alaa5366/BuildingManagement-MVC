using System.Net.Http.Headers;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public async Task<byte[]?> DownloadInvoiceQrAsync(string accessToken, string month, CancellationToken ct = default)
    {
        var path = $"api/v1/mobile/invoices/{Uri.EscapeDataString(month)}/qr";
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
}
