using System;

namespace BuildingManagementMvc.Data.Entities;

/// <summary>Lifecycle state of a customer organization in the SaaS platform.</summary>
public enum TenantStatus : byte { Provisioning = 0, Active = 1, Suspended = 2, Archived = 3 }

/// <summary>Tenant-level membership role; it does not replace building/apartment authorization assignments.</summary>
public enum TenantMembershipRole : byte { Owner = 0, Administrator = 1, BillingManager = 2, Viewer = 3 }

/// <summary>Lifecycle state of an account's membership in one tenant.</summary>
public enum TenantMembershipStatus : byte { Invited = 0, Active = 1, Suspended = 2, Revoked = 3 }

/// <summary>Commercial lifecycle state of a tenant subscription.</summary>
public enum SubscriptionStatus : byte { Trial = 0, Active = 1, PastDue = 2, Suspended = 3, Cancelled = 4, Expired = 5 }

/// <summary>Subscription billing interval.</summary>
public enum SubscriptionBillingCycle : byte { Trial = 0, Monthly = 1, Annual = 2, Quarterly = 3, SemiAnnual = 4 }

/// <summary>State of a server-managed license record.</summary>
public enum LicenseStatus : byte { Active = 0, Suspended = 1, Revoked = 2, Expired = 3 }

/// <summary>Payment channel used for a manually reviewed customer payment.</summary>
public enum ManualPaymentMethod : byte { BankTransfer = 0, Cash = 1, Wallet = 2, Other = 3 }

/// <summary>Review state of a manual payment submission.</summary>
public enum ManualPaymentStatus : byte { PendingReview = 0, Approved = 1, Rejected = 2, Cancelled = 3, Refunded = 4 }

/// <summary>Customer organization and the root ownership boundary for tenant business data.</summary>
public sealed class TenantEntity
{
    public Guid TenantId { get; set; }
    public string TenantKey { get; set; } = "";
    public string Name { get; set; } = "";
    public TenantStatus Status { get; set; } = TenantStatus.Provisioning;
    public bool IsDemo { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Links a canonical user account to a tenant without collapsing its other tenant/building/apartment roles.</summary>
public sealed class TenantMembershipEntity
{
    public Guid MembershipId { get; set; }
    public Guid TenantId { get; set; }
    public Guid AccountId { get; set; }
    public TenantMembershipRole Role { get; set; }
    public TenantMembershipStatus Status { get; set; } = TenantMembershipStatus.Invited;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? JoinedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Commercial plan with configurable monthly/annual pricing and resource limits.</summary>
public sealed class SubscriptionPlanEntity
{
    public Guid PlanId { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public string CurrencyCode { get; set; } = "EGP";
    public decimal MonthlyPrice { get; set; }
    public decimal AnnualPrice { get; set; }
    public decimal QuarterlyPrice { get; set; }
    public decimal SemiAnnualPrice { get; set; }
    public int? MaxBuildings { get; set; }
    public int? MaxUsers { get; set; }
    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Configurable feature entitlement or numeric limit belonging to one subscription plan.</summary>
public sealed class PlanFeatureEntity
{
    public Guid PlanFeatureId { get; set; }
    public Guid PlanId { get; set; }
    public string FeatureKey { get; set; } = "";
    public bool IsEnabled { get; set; }
    public int? LimitValue { get; set; }
    public string? ConfigurationJson { get; set; }
}

/// <summary>Trial or paid subscription term for one tenant. Price and currency are snapshotted for auditability.</summary>
public sealed class SubscriptionEntity
{
    public Guid SubscriptionId { get; set; }
    public Guid TenantId { get; set; }
    public Guid PlanId { get; set; }
    public SubscriptionBillingCycle BillingCycle { get; set; }
    public SubscriptionStatus Status { get; set; }
    public decimal PriceAmount { get; set; }
    public string CurrencyCode { get; set; } = "EGP";
    public DateTime StartedAtUtc { get; set; }
    public DateTime CurrentPeriodStartUtc { get; set; }
    public DateTime CurrentPeriodEndUtc { get; set; }
    public DateTime? TrialStartedAtUtc { get; set; }
    public DateTime? TrialEndsAtUtc { get; set; }
    public DateTime? GraceEndsAtUtc { get; set; }
    public DateTime? CancelledAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Server-side license identity associated with one tenant subscription.</summary>
public sealed class LicenseEntity
{
    public Guid LicenseId { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public string LicenseCode { get; set; } = "";
    public LicenseStatus Status { get; set; }
    public DateTime IssuedAtUtc { get; set; }
    public DateTime ValidFromUtc { get; set; }
    public DateTime ValidUntilUtc { get; set; }
    public DateTime? LastValidatedAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
    public string? RevocationReason { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Manual payment submission; approval is performed only by an authorized platform administrator.</summary>
public sealed class ManualPaymentEntity
{
    public Guid PaymentId { get; set; }
    public Guid TenantId { get; set; }
    public Guid SubscriptionId { get; set; }
    public decimal Amount { get; set; }
    public string CurrencyCode { get; set; } = "EGP";
    public ManualPaymentMethod Method { get; set; }
    public SubscriptionBillingCycle RequestedBillingCycle { get; set; } = SubscriptionBillingCycle.Monthly;
    public ManualPaymentStatus Status { get; set; } = ManualPaymentStatus.PendingReview;
    public string? ExternalReference { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime? ReviewedAtUtc { get; set; }
    public Guid? ReviewedByAccountId { get; set; }
    public string? ReviewNotes { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}

/// <summary>Private-storage metadata for a customer-uploaded payment receipt; never stores a public URL.</summary>
public sealed class PaymentProofEntity
{
    public Guid PaymentProofId { get; set; }
    public Guid PaymentId { get; set; }
    public string StorageKey { get; set; } = "";
    public string OriginalFileName { get; set; } = "";
    public string ContentType { get; set; } = "";
    public long LengthBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public DateTime UploadedAtUtc { get; set; }
    public Guid UploadedByAccountId { get; set; }
}

/// <summary>Append-only audit record for platform actions affecting a tenant, subscription, license or payment.</summary>
public sealed class TenantAuditEventEntity
{
    public Guid TenantAuditEventId { get; set; }
    public Guid TenantId { get; set; }
    public Guid? ActorAccountId { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public string EventType { get; set; } = "";
    public string? ResourceType { get; set; }
    public string? ResourceReference { get; set; }
    public string? CorrelationId { get; set; }
    public string? SafeDetailsJson { get; set; }
}
