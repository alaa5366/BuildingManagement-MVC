namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileSaasPlanDto(
    Guid PlanId, string Code, string Name, string CurrencyCode,
    decimal MonthlyPrice, decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice,
    int? MaxBuildings, int? MaxUsers, bool IsActive, int SubscriptionCount,
    IReadOnlyList<string> EnabledFeatures);
