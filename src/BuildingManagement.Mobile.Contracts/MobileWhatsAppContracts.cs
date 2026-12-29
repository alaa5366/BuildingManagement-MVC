namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileWhatsAppSaveTemplateRequest(string Name, string Message, Guid? Id = null);
public sealed record MobileWhatsAppGenerateRequest(string ApartmentId, string TemplateId,
    string? Amount = null, string? Note = null, string? Share = null, string? Message = null);
public sealed record MobileWhatsAppGenerateResponse(string TemplateName, int ApartmentNumber,
    string Message, string WhatsAppLink, string DeliveryStatus);
