namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileTenantExtendRequest(int Days, string? Reason);
public sealed record MobileTenantStatusRequest(string Status, string? Reason);

public sealed record MobileTenantProvisionPlanOptionDto(Guid PlanId, string Code, string Name, string CurrencyCode, decimal MonthlyPrice, decimal AnnualPrice);
public sealed record MobileTenantProvisionOwnerOptionDto(Guid AccountId, string Name, string Phone);
public sealed record MobileTenantProvisionBuildingOptionDto(string Id, string BuildingNumber, string Name);
public sealed record MobileTenantProvisionOptionsResponse(
    IReadOnlyList<MobileTenantProvisionPlanOptionDto> Plans,
    IReadOnlyList<MobileTenantProvisionOwnerOptionDto> Owners,
    IReadOnlyList<MobileTenantProvisionBuildingOptionDto> Buildings);
public sealed record MobileTenantProvisionRequest(
    string TenantKey, string Name, Guid OwnerAccountId, Guid PlanId,
    bool StartTrial, int TrialDays, DateTime? TrialEndDateUtc, IReadOnlyList<string> BuildingIds);
public sealed record MobileTenantProvisionResponse(Guid TenantId, Guid? SubscriptionId, Guid? LicenseId);
