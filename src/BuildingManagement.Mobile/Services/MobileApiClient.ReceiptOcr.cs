using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public async Task<MobileReceiptParseResponse?> ParseReceiptImageAsync(
        string accessToken, Stream image, string fileName, CancellationToken ct = default)
    {
        using var buffer = new MemoryStream();
        await image.CopyToAsync(buffer, ct);
        if (buffer.Length is <= 0 or > 10 * 1024 * 1024)
            throw new ArgumentException("Receipt image must be between 1 byte and 10 MB.", nameof(image));
        var bytes = buffer.ToArray();

        async Task<HttpResponseMessage> SendAsync(string token)
        {
            using var form = new MultipartFormDataContent();
            using var file = new ByteArrayContent(bytes);
            file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            form.Add(file, "image", Path.GetFileName(fileName));
            using var request = new HttpRequestMessage(HttpMethod.Post, "api/v1/mobile/wallet/parse-receipt")
            {
                Content = form
            };
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            var culture = System.Globalization.CultureInfo.CurrentUICulture.Name;
            if (!string.IsNullOrWhiteSpace(culture))
                request.Headers.AcceptLanguage.Add(new StringWithQualityHeaderValue(culture));
            return await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
        }

        using var response = await SendAsync(accessToken);
        if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
        {
            var refreshed = await RefreshStoredSessionAsync(ct);
            if (refreshed is null) return null;
            using var retry = await SendAsync(refreshed);
            retry.EnsureSuccessStatusCode();
            return await retry.Content.ReadFromJsonAsync<MobileReceiptParseResponse>(cancellationToken: ct);
        }
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadFromJsonAsync<MobileReceiptParseResponse>(cancellationToken: ct);
    }
}
