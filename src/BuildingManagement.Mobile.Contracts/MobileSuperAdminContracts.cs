namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileSuperAdminOverviewResponse(
    int TotalTenants,
    int ActiveTenants,
    int DemoTenants,
    int TotalSubscriptions,
    int ActiveSubscriptions,
    int TrialSubscriptions);
