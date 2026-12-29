namespace BuildingManagement.Mobile.Contracts;

/// <summary>Options for generating an apartment quick-login QR.</summary>
public sealed record MobileQuickQrRequest(int ValidityMinutes, bool OneTime, int MaxUses);

/// <summary>Options for generating an apartment welcome message.</summary>
public sealed record MobileApartmentWelcomeRequest(int ValidityHours);

/// <summary>Quick-login QR data for the mobile apartment-management screen.</summary>
public sealed record MobileApartmentQrResponse(string Url, string QrBase64, int ValidityMinutes, bool OneTime, int MaxUses);

/// <summary>Recovery QR and WhatsApp draft for a resident account.</summary>
public sealed record MobileApartmentRecoveryQrResponse(string BuildingName, int ApartmentNumber,
    string ApartmentPhone, string QuickUrl, string WhatsAppLink, string QrBase64, int ExpiresInMinutes);

/// <summary>Welcome message, links and QR for an apartment.</summary>
public sealed record MobileApartmentWelcomeResponse(string BuildingName, string BuildingNumber,
    int ApartmentNumber, string ApartmentPhone, string FloorLabel, string QuickUrl, string MessageText,
    string WhatsAppLink, string QrBase64, int ValidityHours);
