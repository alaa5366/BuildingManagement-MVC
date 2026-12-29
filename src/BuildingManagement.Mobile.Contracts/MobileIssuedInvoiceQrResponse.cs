namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileIssuedInvoiceQrResponse(string VerificationUrl, string QrBase64);
