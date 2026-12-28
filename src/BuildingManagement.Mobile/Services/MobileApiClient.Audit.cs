using System.Net;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public async Task<MobileDownloadedFile?> DownloadAuditCsvAsync(
        string accessToken, string? action, string? severity, CancellationToken ct = default)
    {
        var query = "api/v1/mobile/superadmin/audit/export.csv"
            + (string.IsNullOrWhiteSpace(action) ? "" : "?action=" + Uri.EscapeDataString(action));
        if (!string.IsNullOrWhiteSpace(severity))
            query += (query.Contains('?') ? "&" : "?") + "severity=" + Uri.EscapeDataString(severity);

        using var response = await SendAuthorizedAsync(HttpMethod.Get, query, accessToken, ct);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAuthorizedAsync(HttpMethod.Get, query, refreshed, ct);
            retry.EnsureSuccessStatusCode();
            return new MobileDownloadedFile(await retry.Content.ReadAsByteArrayAsync(ct),
                retry.Content.Headers.ContentType?.MediaType ?? "text/csv");
        }

        response.EnsureSuccessStatusCode();
        return new MobileDownloadedFile(await response.Content.ReadAsByteArrayAsync(ct),
            response.Content.Headers.ContentType?.MediaType ?? "text/csv");
    }
}
