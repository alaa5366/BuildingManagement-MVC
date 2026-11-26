namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileSuperAdminOverviewResponse(
    int TotalTenants,
    int ActiveTenants,
    int DemoTenants,
    int TotalSubscriptions,
    int ActiveSubscriptions,
    int TrialSubscriptions);

public sealed record MobileSuperAdminSubscriptionDto(
    Guid TenantId,
    string TenantName,
    string TenantKey,
    string TenantStatus,
    bool IsDemo,
    string PlanName,
    string SubscriptionStatus,
    string BillingCycle,
    decimal PriceAmount,
    string CurrencyCode,
    DateTime CurrentPeriodEndUtc);

public sealed record MobileSuperAdminSubscriptionsResponse(
    IReadOnlyList<MobileSuperAdminSubscriptionDto> Items);
