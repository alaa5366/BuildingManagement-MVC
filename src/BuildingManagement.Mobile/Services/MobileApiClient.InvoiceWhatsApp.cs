using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<MobileInvoiceWhatsAppResponse?> GenerateInvoiceWhatsAppDraftAsync(
        string accessToken, MobileInvoiceWhatsAppRequest request, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileInvoiceWhatsAppResponse>(HttpMethod.Post,
            "api/v1/mobile/invoices/whatsapp", accessToken, request, ct);
}
