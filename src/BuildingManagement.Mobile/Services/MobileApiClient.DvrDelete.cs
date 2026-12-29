using System.Text.Json;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<JsonElement?> DeleteDvrAsync(string accessToken, string dvrId, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Delete,
            $"api/v1/mobile/media/dvrs/{Uri.EscapeDataString(dvrId)}", accessToken, null, ct);
}
