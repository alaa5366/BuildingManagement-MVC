namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileTenantBillingPlanDto(
    Guid PlanId, string Name, string CurrencyCode, decimal MonthlyPrice,
    decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice);

public sealed record MobileTenantPaymentDto(
    Guid PaymentId, decimal Amount, string CurrencyCode, string Method, string BillingCycle,
    string Status, string? ExternalReference, DateTimeOffset SubmittedAtUtc,
    DateTimeOffset? ReviewedAtUtc, Guid? PaymentProofId);

public sealed record MobileTenantBillingSummaryDto(
    string TenantName, string TenantKey, string TenantRole, string PlanName,
    string SubscriptionStatus, string BillingCycle,
    decimal MonthlyPrice, decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice,
    decimal CurrentPrice, string CurrencyCode,
    DateTime PeriodStartUtc, DateTime PeriodEndUtc, DateTime? TrialEndsAtUtc,
    IReadOnlyList<MobileTenantBillingPlanDto> AvailablePlans,
    IReadOnlyList<MobileTenantPaymentDto> Payments);

public sealed record MobileTenantSubscriptionStartRequest(Guid PlanId, string BillingCycle);
