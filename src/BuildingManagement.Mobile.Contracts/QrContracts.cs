namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileQrApartmentOption(string ApartmentId, int ApartmentNumber, string FloorLabel, string Owner)
{
    public string DisplayLabel => string.IsNullOrWhiteSpace(Owner)
        ? $"شقة {ApartmentNumber} - {FloorLabel}"
        : $"شقة {ApartmentNumber} - {Owner} - {FloorLabel}";
}

public sealed record MobileQrAccessLinkRequest(string ApartmentId, int Minutes, bool OneTime);
public sealed record MobileQrAccessLinkResponse(string ApartmentId, int ApartmentNumber, string BuildingName, string Url, DateTime ExpiresAtUtc, bool OneTime);
