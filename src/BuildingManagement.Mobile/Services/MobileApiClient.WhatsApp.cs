using System.Text.Json;
using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<JsonElement?> SaveWhatsAppTemplateAsync(
        string accessToken, MobileWhatsAppSaveTemplateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Post, "api/v1/mobile/whatsapp/templates", accessToken, request, ct);

    public Task<JsonElement?> DeleteWhatsAppTemplateAsync(
        string accessToken, Guid templateId, CancellationToken ct = default) =>
        SendAuthorizedJsonElementAsync(HttpMethod.Delete,
            $"api/v1/mobile/whatsapp/templates/{templateId:D}", accessToken, null, ct);

    public Task<MobileWhatsAppGenerateResponse?> GenerateWhatsAppDraftAsync(
        string accessToken, MobileWhatsAppGenerateRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileWhatsAppGenerateResponse>(HttpMethod.Post,
            "api/v1/mobile/whatsapp/generate", accessToken, request, ct);
}
