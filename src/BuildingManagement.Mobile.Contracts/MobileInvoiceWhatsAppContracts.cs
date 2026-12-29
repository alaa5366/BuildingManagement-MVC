namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileInvoiceWhatsAppRequest(string ApartmentId, string? Month = null);
public sealed record MobileInvoiceWhatsAppResponse(string InvoiceNumber, int ApartmentNumber,
    string Message, string WhatsAppLink, string DeliveryStatus);
