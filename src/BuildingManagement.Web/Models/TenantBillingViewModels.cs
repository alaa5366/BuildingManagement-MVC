using System.ComponentModel.DataAnnotations;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;

namespace BuildingManagementMvc.Models;

/// <summary>Tenant billing page, including the current subscription and recent manual payment requests.</summary>
public sealed class TenantBillingIndexVm
{
    /// <summary>Gets or sets the tenant display name.</summary>
    public string TenantName { get; set; } = "";
    /// <summary>Gets or sets the tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the tenant billing role.</summary>
    public string TenantRole { get; set; } = "";
    /// <summary>Gets or sets the current plan name.</summary>
    public string PlanName { get; set; } = "";
    /// <summary>Gets or sets the subscription status.</summary>
    public SubscriptionStatus SubscriptionStatus { get; set; }
    /// <summary>Gets or sets the current billing cycle.</summary>
    public SubscriptionBillingCycle BillingCycle { get; set; }
    /// <summary>Gets or sets the current monthly plan price.</summary>
    public decimal MonthlyPrice { get; set; }
    /// <summary>Gets or sets the current annual plan price.</summary>
    public decimal AnnualPrice { get; set; }
    public decimal QuarterlyPrice { get; set; }
    public decimal SemiAnnualPrice { get; set; }
    /// <summary>Gets or sets the current subscription price snapshot.</summary>
    public decimal CurrentPrice { get; set; }
    /// <summary>Gets or sets the ISO currency code.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the current period start.</summary>
    public DateTime PeriodStartUtc { get; set; }
    /// <summary>Gets or sets the current period end.</summary>
    public DateTime PeriodEndUtc { get; set; }
    /// <summary>Gets or sets the trial end timestamp.</summary>
    public DateTime? TrialEndsAtUtc { get; set; }
    /// <summary>Gets or sets recent payment requests.</summary>
    public List<TenantPaymentSummaryVm> Payments { get; set; } = new();
    /// <summary>Gets or sets active plan choices for a replacement subscription.</summary>
    public List<TenantBillingPlanOptionVm> AvailablePlans { get; set; } = new();
}

/// <summary>One active plan offered when starting a replacement subscription.</summary>
public sealed class TenantBillingPlanOptionVm
{
    /// <summary>Gets or sets the plan identifier.</summary>
    public Guid PlanId { get; set; }
    /// <summary>Gets or sets the plan display name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the ISO currency code.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the monthly price.</summary>
    public decimal MonthlyPrice { get; set; }
    /// <summary>Gets or sets the annual price.</summary>
    public decimal AnnualPrice { get; set; }
    public decimal QuarterlyPrice { get; set; }
    public decimal SemiAnnualPrice { get; set; }
}
/// <summary>Safe tenant payment history row.</summary>
public sealed class TenantPaymentSummaryVm
{
    /// <summary>Gets or sets the payment identifier.</summary>
    public Guid PaymentId { get; set; }
    /// <summary>Gets or sets the amount.</summary>
    public decimal Amount { get; set; }
    /// <summary>Gets or sets the currency code.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the payment method.</summary>
    public string Method { get; set; } = "";
    /// <summary>Gets or sets the requested billing cycle.</summary>
    public string BillingCycle { get; set; } = "";
    /// <summary>Gets or sets the payment review status.</summary>
    public string Status { get; set; } = "";
    /// <summary>Gets or sets the external reference.</summary>
    public string? ExternalReference { get; set; }
    /// <summary>Gets or sets the submission timestamp.</summary>
    public DateTime SubmittedAtUtc { get; set; }
    /// <summary>Gets or sets the review timestamp.</summary>
    public DateTime? ReviewedAtUtc { get; set; }
    /// <summary>Gets or sets the payment proof identifier.</summary>
    public Guid? PaymentProofId { get; set; }
}

/// <summary>Manual payment submission form. Amount and currency are intentionally absent.</summary>
public sealed class TenantPaymentSubmissionVm
{
    /// <summary>Gets or sets the requested subscription billing cycle.</summary>
    [Required]
    public SubscriptionBillingCycle BillingCycle { get; set; } = SubscriptionBillingCycle.Monthly;
    /// <summary>Gets or sets the declared payment method.</summary>
    [Required]
    public ManualPaymentMethod Method { get; set; } = ManualPaymentMethod.BankTransfer;
    /// <summary>Gets or sets the optional bank or wallet reference.</summary>
    [StringLength(160)]
    public string? ExternalReference { get; set; }
    /// <summary>Gets or sets the payment proof upload.</summary>
    [Required]
    public IFormFile? ProofFile { get; set; }
}

/// <summary>One pending manual payment in the platform review queue.</summary>
public sealed class PlatformPaymentListItemVm
{
    /// <summary>Gets or sets the payment identifier.</summary>
    public Guid PaymentId { get; set; }
    /// <summary>Gets or sets the tenant name.</summary>
    public string TenantName { get; set; } = "";
    /// <summary>Gets or sets the tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the amount.</summary>
    public decimal Amount { get; set; }
    /// <summary>Gets or sets the currency code.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the method.</summary>
    public string Method { get; set; } = "";
    /// <summary>Gets or sets the requested billing cycle.</summary>
    public string BillingCycle { get; set; } = "";
    /// <summary>Gets or sets the external reference.</summary>
    public string? ExternalReference { get; set; }
    /// <summary>Gets or sets the submission timestamp.</summary>
    public DateTime SubmittedAtUtc { get; set; }
    /// <summary>Gets or sets the proof identifier.</summary>
    public Guid? PaymentProofId { get; set; }
}

/// <summary>Platform review details for a single payment.</summary>
public sealed class PlatformPaymentReviewVm
{
    /// <summary>Gets or sets the payment identifier.</summary>
    public Guid PaymentId { get; set; }
    /// <summary>Gets or sets the tenant identifier.</summary>
    public Guid TenantId { get; set; }
    /// <summary>Gets or sets the tenant name.</summary>
    public string TenantName { get; set; } = "";
    /// <summary>Gets or sets the tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the payment amount.</summary>
    public decimal Amount { get; set; }
    /// <summary>Gets or sets the currency code.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the payment method.</summary>
    public string Method { get; set; } = "";
    /// <summary>Gets or sets the requested billing cycle.</summary>
    public string BillingCycle { get; set; } = "";
    /// <summary>Gets or sets the external reference.</summary>
    public string? ExternalReference { get; set; }
    /// <summary>Gets or sets the submission timestamp.</summary>
    public DateTime SubmittedAtUtc { get; set; }
    /// <summary>Gets or sets the proof identifier.</summary>
    public Guid? PaymentProofId { get; set; }
    /// <summary>Gets or sets the optional review notes.</summary>
    [StringLength(1000)]
    public string? ReviewNotes { get; set; }
}
