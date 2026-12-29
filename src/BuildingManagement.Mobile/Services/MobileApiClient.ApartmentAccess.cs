using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<MobileApartmentQrResponse?> GenerateApartmentQuickQrAsync(
        string accessToken, string apartmentId, MobileQuickQrRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileApartmentQrResponse>(HttpMethod.Post,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/quick-qr",
            accessToken, request, ct);

    public Task<MobileApartmentRecoveryQrResponse?> IssueApartmentRecoveryQrAsync(
        string accessToken, string apartmentId, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileApartmentRecoveryQrResponse>(HttpMethod.Post,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/recovery-qr",
            accessToken, null, ct);

    public Task<JsonElement?> CancelApartmentRecoveryQrAsync(
        string accessToken, string apartmentId, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Delete,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/recovery-qr",
            accessToken, null, ct);

    public Task<MobileApartmentWelcomeResponse?> GenerateApartmentWelcomeAsync(
        string accessToken, string apartmentId, MobileApartmentWelcomeRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileApartmentWelcomeResponse>(HttpMethod.Post,
            $"api/v1/mobile/building-management/apartments/{Uri.EscapeDataString(apartmentId)}/welcome",
            accessToken, request, ct);
}
