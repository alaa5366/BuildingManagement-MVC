namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileBuildingManagementResponse(
    string BuildingId,
    string BuildingName,
    string BuildingNumber,
    IReadOnlyList<MobileFloorManagementDto> Floors,
    IReadOnlyList<MobileApartmentManagementDto> Apartments);

public sealed record MobileFloorManagementDto(string Id, string Label, int Order, int ApartmentCount, bool IsDeleted = false);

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
    string DisabledReason,
    string Email,
    string Notes,
    bool IsDeleted = false);

public sealed record MobileApartmentStatusRequest(string Action, string? Reason);
public sealed record MobileSuperAdminBuildingUpdateRequest(
    string Name, string? BuildingNumber, string? AdminWhatsapp, string? LogoUrl);
public sealed record MobileApartmentStatusResponse(string ApartmentId, bool IsClosed, bool IsDisabled, string DisabledReason);
public sealed record MobileApartmentUpdateRequest(string Owner, string Label, decimal MonthlyFee, string? Notes, string? Email);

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

public sealed record MobileSuperAdminAccountDto(
    Guid AccountId, Guid PersonId, string Name, string? Phone, string? Email, string Roles,
    string RoleContexts, byte AccountStatus, string StatusLabel, bool MustChangePin,
    bool IsArchived, bool IsDuplicatePhone, int ActiveRoleCount, bool CanManagePin,
    bool RequiresIdentityVerificationForPin, bool CanChangeStatus, DateTime? LastLoginAtUtc);
public sealed record MobileSuperAdminAccountsResponse(
    IReadOnlyList<MobileSuperAdminAccountDto> Items, int Total, int Page, int PageSize,
    int TotalPages, int TotalAccounts, int ActiveAccounts, int InactiveAccounts,
    int DuplicatePhoneAccounts, int AccountsWithoutActiveRole);
public sealed record MobileAccountStatusRequest(bool Activate, bool IdentityVerified);
public sealed record MobileAccountPinResetRequest(bool IdentityVerified);
public sealed record MobileAccountMutationResponse(bool Success, string Message, string? TemporaryPin = null);

public sealed record MobileSuperAdminBuildingSummary(
    string Id, string BuildingNumber, string Name, int FloorsCount, int ApartmentsCount, string AdminWhatsapp);
public sealed record MobileSuperAdminBuildingsResponse(
    IReadOnlyList<MobileSuperAdminBuildingSummary> Items, int Total, int Page, int PageSize, int TotalPages);
public sealed record MobileSuperAdminBuildingCreateRequest(string Name, string? BuildingNumber, string AdminWhatsapp, string? LogoUrl, bool AddDefaultExpenseCategories, bool AddDefaultRevenueCategories);
public sealed record MobileSuperAdminBuildingCreateResponse(string Id, string BuildingNumber, string Name);
public sealed record MobileSuperAdminFloorCreateRequest(string Label);
public sealed record MobileSuperAdminApartmentCreateRequest(string FloorId);
public sealed record MobileSuperAdminApartmentUpdateRequest(
    string Owner, string Label, decimal MonthlyFee, string? Notes, string? Email);public sealed record MobileDemoRequestDto(Guid Id, string Name, string Organization, string Email, string? Phone, string? BuildingCountRange, string? Message, byte Status, DateTime SubmittedAtUtc);
public sealed record MobileDemoRequestsResponse(IReadOnlyList<MobileDemoRequestDto> Items, int Total, int Page, int PageSize);
public sealed record MobileDemoRequestStatusRequest(byte Status);
public sealed record MobileCameraDto(string Id, string Name, int Channel, string RtspPath, bool IsActive);
public sealed record MobileDvrDeviceDto(
    string Id, string BuildingId, string Name, string IpAddress, int Port, string Brand,
    string Username, bool IsActive, IReadOnlyList<MobileCameraDto> Cameras);
public sealed record MobileDvrDevicesResponse(IReadOnlyList<MobileDvrDeviceDto> Items);
public sealed record MobileDvrCreateRequest(string Name, string IpAddress, int Port, string Brand, string Username, string Password);
public sealed record MobileDvrUpdateRequest(string Name, string IpAddress, int Port, string Brand, string Username, string? NewPassword, bool IsActive);
public sealed record MobileCameraCreateRequest(string Name, int Channel, string? RtspPath);
public sealed record MobileCameraUpdateRequest(string Name, int Channel, string? RtspPath, bool IsActive);
public sealed record MobileMediaMutationResponse(bool Success, string Message, MobileDvrDeviceDto? Device = null);
