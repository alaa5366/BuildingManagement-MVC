namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileSaasPlanDto(
    Guid PlanId, string Code, string Name, string CurrencyCode,
    decimal MonthlyPrice, decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice,
    int? MaxBuildings, int? MaxUsers, bool IsActive, int SubscriptionCount,
    IReadOnlyList<string> EnabledFeatures);

public sealed record MobilePlanFeatureDto(string Key, string Name, string Description, bool SupportsLimit);
public sealed record MobilePlanFeatureSelection(string Key, bool Enabled, int? Limit);
public sealed record MobilePlanCreateRequest(
    string Code, string Name, string CurrencyCode,
    decimal MonthlyPrice, decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice,
    int? MaxBuildings, int? MaxUsers, int SortOrder,
    IReadOnlyList<MobilePlanFeatureSelection> Features);
