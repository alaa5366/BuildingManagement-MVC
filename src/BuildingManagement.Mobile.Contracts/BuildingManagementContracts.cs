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
public sealed record MobileResidentManagementDto(
    string Id, string ApartmentId, string Name, string Phone, string Whatsapp, string Email,
    bool IsPrimary, bool IsOwner, bool IsActive, bool IsDisabled, string DisabledReason, int? AccountStatus);
public sealed record MobileResidentsResponse(IReadOnlyList<MobileResidentManagementDto> Residents);
public sealed record MobileResidentCreateRequest(
    string ApartmentId, string Name, string Phone, string? Whatsapp, string? Email,
    bool IsPrimary, bool IsOwner, Guid? ExistingPersonId = null);
public sealed record MobileResidentUpdateRequest(
    string Name, string Phone, string? Whatsapp, string? Email, bool IsPrimary, bool IsOwner);
public sealed record MobileResidentMoveRequest(string TargetApartmentId);
public sealed record MobileResidentStatusRequest(string Action, string? Reason);
