namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileFinanceRecordCreateRequest(
    string Month, string CategoryId, string Note, decimal Amount, string Date, string CommandId);

public sealed record MobileFinanceRecordReverseRequest(string Reason, string CommandId);
public sealed record MobileFinanceRecordMutationResponse(string RecordId, string Kind, string Status, string Month);
public sealed record MobileFinanceItemDto(string Id, string CategoryId, string Note, decimal Amount, string Date);
public sealed record MobileFinanceCategoryDto(string Id, string Name, string Color, bool Active, int Order);
public sealed record MobileFinancePageResponse(string Month, IReadOnlyList<MobileFinanceItemDto> Items,
    IReadOnlyList<MobileFinanceCategoryDto> Categories, decimal Total);
