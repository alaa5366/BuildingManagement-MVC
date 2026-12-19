namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileSaasPaymentDto(
    Guid PaymentId, string TenantName, string TenantKey, decimal Amount, string CurrencyCode,
    string Method, string BillingCycle, string ExternalReference, DateTimeOffset SubmittedAtUtc,
    bool HasProof);

public sealed record MobileSaasPaymentsResponse(IReadOnlyList<MobileSaasPaymentDto> Items);
public sealed record MobileSaasPaymentReviewRequest(bool Approve, string? ReviewNotes);
