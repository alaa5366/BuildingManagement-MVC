namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileBuildingManagementResponse(
    string BuildingId,
    string BuildingName,
    string BuildingNumber,
    IReadOnlyList<MobileFloorManagementDto> Floors,
    IReadOnlyList<MobileApartmentManagementDto> Apartments);

public sealed record MobileFloorManagementDto(string Id, string Label, int Order, int ApartmentCount);

public sealed record MobileApartmentManagementDto(
    string Id,
    string FloorId,
    string FloorLabel,
    int Number,
    string Label,
    string Owner,
    string Phone,
    decimal MonthlyFee,
    bool IsClosed,
    bool IsDisabled,
    string DisabledReason);

public sealed record MobileApartmentStatusRequest(string Action, string? Reason);
public sealed record MobileApartmentStatusResponse(string ApartmentId, bool IsClosed, bool IsDisabled, string DisabledReason);
