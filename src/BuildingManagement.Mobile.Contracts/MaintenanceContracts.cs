namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileMaintenanceDto(
    string Id,
    string Title,
    string Description,
    string Date,
    string Status,
    string Vendor,
    decimal PostedCost,
    bool AddedToExpense);

public sealed record MobileMaintenancePageResponse(
    IReadOnlyList<MobileMaintenanceDto> Items,
    int CurrentPage,
    int PageSize,
    int TotalItems,
    int TotalPages);

public sealed record MobileMaintenanceCreateRequest(string Title, string? Description, string? Category);
public sealed record MobileMaintenanceRecordRequest(string Title, string? Description, string Date, string? Vendor, string Status);
public sealed record MobileMaintenanceStatusRequest(string Status, string? Reason);

public sealed record MobileMaintenancePostExpenseRequest(decimal Amount);
