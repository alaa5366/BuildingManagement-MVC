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

public sealed record MobileManagedAdminDto(
    string AccountId, string Name, string Phone, IReadOnlyList<string> BuildingIds,
    bool IsActive, IReadOnlyList<string> Permissions, string? CreatedAt);
public sealed record MobileManagedAdminsResponse(IReadOnlyList<MobileManagedAdminDto> Items, int Total);
public sealed record MobileManagedAdminCreateRequest(
    string Name, string Phone, string BuildingId, string? Pin,
    IReadOnlyList<string> Permissions, bool LinkExistingResident = false);
public sealed record MobileManagedAdminUpdateRequest(
    string Name, string Phone, IReadOnlyList<string> Permissions, bool IsActive);
public sealed record MobileManagedAdminStatusRequest(bool Activate);
public sealed record MobileManagedAdminPinRequest(string NewPin);
public sealed record MobileManagedAdminMutationResponse(bool Success, string Message, string? AccountId = null);
