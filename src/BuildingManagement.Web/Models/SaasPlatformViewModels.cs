using BuildingManagementMvc.Data.Entities;
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace BuildingManagementMvc.Models;

/// <summary>Summary of tenants and their current SaaS provisioning state.</summary>
public sealed class SaasPlatformIndexVm
{
    /// <summary>Gets or sets the tenant rows.</summary>
    public List<SaasTenantListItemVm> Tenants { get; set; } = new();
}

/// <summary>One tenant row in the platform overview.</summary>
public sealed class SaasTenantListItemVm
{
    /// <summary>Gets or sets the tenant identifier.</summary>
    public Guid TenantId { get; set; }
    /// <summary>Gets or sets the tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the display name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the tenant status.</summary>
    public string Status { get; set; } = "";
    /// <summary>Gets or sets the number of assigned buildings.</summary>
    public int BuildingCount { get; set; }
    /// <summary>Gets or sets the number of memberships.</summary>
    public int MembershipCount { get; set; }
    /// <summary>Gets or sets the current subscription status.</summary>
    public string SubscriptionStatus { get; set; } = "None";
    /// <summary>Gets or sets the current plan name.</summary>
    public string PlanName { get; set; } = "—";
    /// <summary>
    /// Gets or sets the effective end of the current subscription period:
    /// the trial end for trial subscriptions, the grace end for past-due ones,
    /// and the paid period end otherwise (same rule as access validation).
    /// </summary>
    public DateTime? PeriodEndsAtUtc { get; set; }
    /// <summary>Gets or sets the creation timestamp.</summary>
    public DateTime CreatedAtUtc { get; set; }
}

/// <summary>Tenant provisioning form and its server-populated choices.</summary>
public sealed class SaasTenantProvisionVm
{
    /// <summary>Gets or sets the unique tenant key.</summary>
    [Required, StringLength(64, MinimumLength = 2), RegularExpression("^[A-Za-z0-9][A-Za-z0-9-]{1,63}$")]
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the tenant display name.</summary>
    [Required, StringLength(160, MinimumLength = 2)]
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the canonical owner account identifier.</summary>
    [Required]
    public Guid? OwnerAccountId { get; set; }
    /// <summary>Gets or sets the selected subscription plan identifier.</summary>
    [Required]
    public Guid? PlanId { get; set; }
    /// <summary>Gets or sets whether the new tenant receives a free trial.</summary>
    public bool StartTrial { get; set; } = false;
    /// <summary>Gets or sets the trial duration when no explicit end date is supplied.</summary>
    [Range(1, 3650)]
    public int TrialDays { get; set; } = 14;
    /// <summary>Gets or sets an optional UTC calendar date on which the trial expires.</summary>
    [DataType(DataType.Date)]
    public DateTime? TrialEndDateUtc { get; set; }
    /// <summary>Gets or sets the explicitly selected unassigned building identifiers.</summary>
    public List<string> BuildingIds { get; set; } = new();
    /// <summary>Gets or sets active plan options populated by the server.</summary>
    public List<SelectListItem> PlanOptions { get; set; } = new();
    /// <summary>Gets or sets active canonical owner account options populated by the server.</summary>
    public List<SelectListItem> OwnerOptions { get; set; } = new();
    /// <summary>Gets or sets unassigned building options populated by the server.</summary>
    public List<SelectListItem> BuildingOptions { get; set; } = new();
}

/// <summary>Platform subscription plan editor form.</summary>
public sealed class SaasPlanEditorVm
{
    /// <summary>Gets or sets the unique plan code.</summary>
    [Required, StringLength(32, MinimumLength = 2), RegularExpression("^[A-Za-z0-9][A-Za-z0-9-]{1,31}$")]
    public string Code { get; set; } = "";
    /// <summary>Gets or sets the plan display name.</summary>
    [Required, StringLength(100, MinimumLength = 2)]
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the ISO currency code.</summary>
    [Required, StringLength(3, MinimumLength = 3), RegularExpression("^[A-Za-z]{3}$")]
    public string CurrencyCode { get; set; } = "EGP";
    /// <summary>Gets or sets the monthly price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal MonthlyPrice { get; set; }
    /// <summary>Gets or sets the annual price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal AnnualPrice { get; set; }
    /// <summary>Gets or sets the quarterly price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal QuarterlyPrice { get; set; }
    /// <summary>Gets or sets the semiannual price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal SemiAnnualPrice { get; set; }
    /// <summary>Gets or sets the optional building limit.</summary>
    [Range(1, 100000)]
    public int? MaxBuildings { get; set; }
    /// <summary>Gets or sets the optional user limit.</summary>
    [Range(1, 1000000)]
    public int? MaxUsers { get; set; }
    /// <summary>Gets or sets the plan feature selections.</summary>
    public List<SaasPlanFeatureEditorVm> Features { get; set; } = new();
    /// <summary>Gets or sets the plan sort order.</summary>
    [Range(0, 100000)]
    public int SortOrder { get; set; }
}

/// <summary>One server-catalogued plan feature selection.</summary>
public sealed class SaasPlanFeatureEditorVm
{
    public string FeatureKey { get; set; } = "";
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public bool IsEnabled { get; set; }
    [Range(0, 1000000)]
    public int? LimitValue { get; set; }
}
/// <summary>Subscription plan row in the platform catalog.</summary>
public sealed class SaasPlanListItemVm
{
    /// <summary>Gets or sets the plan identifier.</summary>
    public Guid PlanId { get; set; }
    /// <summary>Gets or sets the plan code.</summary>
    public string Code { get; set; } = "";
    /// <summary>Gets or sets the plan name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the currency.</summary>
    public string CurrencyCode { get; set; } = "";
    /// <summary>Gets or sets the monthly price.</summary>
    public decimal MonthlyPrice { get; set; }
    /// <summary>Gets or sets the annual price.</summary>
    public decimal AnnualPrice { get; set; }
    /// <summary>Gets or sets the quarterly price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal QuarterlyPrice { get; set; }
    /// <summary>Gets or sets the semiannual price.</summary>
    [Range(typeof(decimal), "0", "1000000000")]
    public decimal SemiAnnualPrice { get; set; }
    /// <summary>Gets or sets the building limit.</summary>
    public int? MaxBuildings { get; set; }
    /// <summary>Gets or sets the user limit.</summary>
    public int? MaxUsers { get; set; }
    /// <summary>Gets or sets whether the plan is available for new subscriptions.</summary>
    public bool IsActive { get; set; }
    /// <summary>Gets or sets enabled feature keys for localized display.</summary>
    public List<string> EnabledFeatures { get; set; } = new();    /// <summary>Gets or sets the number of subscriptions using the plan.</summary>
    public int SubscriptionCount { get; set; }
}

/// <summary>Tenant detail page, including memberships, assigned buildings, subscription and audit history.</summary>
public sealed class SaasTenantDetailsVm
{
    /// <summary>Gets or sets the tenant identifier.</summary>
    public Guid TenantId { get; set; }
    /// <summary>Gets or sets the tenant key.</summary>
    public string TenantKey { get; set; } = "";
    /// <summary>Gets or sets the tenant name.</summary>
    public string Name { get; set; } = "";
    /// <summary>Gets or sets the tenant status.</summary>
    public string Status { get; set; } = "";
    /// <summary>Gets or sets the creation timestamp.</summary>
    public DateTime CreatedAtUtc { get; set; }
    /// <summary>Gets or sets the assigned building labels.</summary>
    public List<string> Buildings { get; set; } = new();
    /// <summary>Gets or sets the member labels.</summary>
    public List<SaasTenantMemberVm> Members { get; set; } = new();
    public List<SelectListItem> AvailableMemberOptions { get; set; } = new();
    public List<SelectListItem> MembershipRoleOptions { get; set; } = new();
    /// <summary>Gets or sets the subscription summary labels.</summary>
    public List<SaasTenantSubscriptionVm> Subscriptions { get; set; } = new();
    /// <summary>Gets or sets recent tenant audit event summaries.</summary>
    public List<string> AuditEvents { get; set; } = new();
}
/// <summary>A typed subscription summary for localized tenant details.</summary>
public sealed class SaasTenantSubscriptionVm
{
    public string PlanName { get; set; } = "";
    public SubscriptionStatus Status { get; set; }
    public SubscriptionBillingCycle BillingCycle { get; set; }
    public decimal PriceAmount { get; set; }
    public string CurrencyCode { get; set; } = "";
    public DateTime CurrentPeriodEndUtc { get; set; }
}
/// <summary>One canonical account membership in a tenant.</summary>
public sealed class SaasTenantMemberVm
{
    /// <summary>Gets or sets the membership identifier.</summary>
    public Guid MembershipId { get; set; }
    /// <summary>Gets or sets the canonical account identifier.</summary>
    public Guid AccountId { get; set; }
    /// <summary>Gets or sets the member display name.</summary>
    public string DisplayName { get; set; } = "";
    /// <summary>Gets or sets the member email.</summary>
    public string? Email { get; set; }
    /// <summary>Gets or sets the member phone number.</summary>
    public string? Phone { get; set; }
    /// <summary>Gets or sets the tenant role.</summary>
    public TenantMembershipRole Role { get; set; }
    /// <summary>Gets or sets the membership status.</summary>
    public TenantMembershipStatus Status { get; set; }
    /// <summary>Gets or sets the membership creation time.</summary>
    public DateTime CreatedAtUtc { get; set; }
}
