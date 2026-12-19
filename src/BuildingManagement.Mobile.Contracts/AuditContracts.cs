namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileAuditEntryDto(
    string Id, string Action, string Severity, string? BuildingId, string? ApartmentId,
    string? UserId, string? UserRole, DateTimeOffset? CreatedAt, string Details);

public sealed record MobileAuditPageResponse(
    IReadOnlyList<MobileAuditEntryDto> Items, int Total, int Page, int PageSize, int TotalPages);
