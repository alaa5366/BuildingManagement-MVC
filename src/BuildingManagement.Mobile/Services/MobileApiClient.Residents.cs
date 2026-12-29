using System.Text.Json;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<JsonElement?> DeleteResidentAsync(string accessToken, string residentId, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Delete,
            $"api/v1/mobile/admin/residents/{Uri.EscapeDataString(residentId)}",
            accessToken, null, ct);
}
