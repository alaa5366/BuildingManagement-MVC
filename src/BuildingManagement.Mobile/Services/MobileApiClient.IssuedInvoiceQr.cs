using BuildingManagement.Mobile.Contracts;

namespace BuildingManagement.Mobile.Services;

public sealed partial class MobileApiClient
{
    public Task<MobileIssuedInvoiceQrResponse?> GetIssuedInvoiceQrAsync(
        string accessToken, string invoiceNumber, CancellationToken ct = default) =>
        SendAuthorizedJsonAsync<MobileIssuedInvoiceQrResponse>(HttpMethod.Get,
            $"api/v1/mobile/invoices/issued/{Uri.EscapeDataString(invoiceNumber)}/qr",
            accessToken, null, ct);
}
