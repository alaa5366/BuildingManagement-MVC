using System.Security.Claims;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Platform SuperAdmin workspace for SaaS plans, tenant provisioning and tenant oversight.</summary>
[Authorize(Roles = "superadmin")]
public sealed partial class SaasPlatformController : Controller
{
    private readonly SaasPlatformQueryService _queries;
    private readonly SaasPlatformPlanService _plans;
    private readonly DemoRequestService _demoRequests;
    private readonly TenantProvisioningService _provisioning;
    private readonly TenantBillingService _billing;
    private readonly TenantMembershipManagementService _memberships;
    private readonly TenantPlatformStatusService _tenantStatus;
    private readonly TenantSubscriptionAdministrationService _subscriptionAdministration;
    private readonly IAuditLogger _audit;
    private readonly ILogger<SaasPlatformController> _logger;

    /// <summary>Initializes the SaaS platform controller.</summary>
    public SaasPlatformController(
        SaasPlatformQueryService queries,
        SaasPlatformPlanService plans,
        DemoRequestService demoRequests,
        TenantProvisioningService provisioning,
        TenantBillingService billing,
        TenantMembershipManagementService memberships,
        TenantPlatformStatusService tenantStatus,
        TenantSubscriptionAdministrationService subscriptionAdministration,
        IAuditLogger audit,
        ILogger<SaasPlatformController> logger)
    {
        _queries = queries;
        _plans = plans;
        _demoRequests = demoRequests;
        _provisioning = provisioning;
        _billing = billing;
        _memberships = memberships;
        _tenantStatus = tenantStatus;
        _subscriptionAdministration = subscriptionAdministration;
        _audit = audit;
        _logger = logger;
    }

    /// <summary>Displays the tenant portfolio and its current subscription/building summaries.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
        => View(await _queries.GetTenantOverviewAsync(cancellationToken));

    private string? CurrentActorId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private static string ProvisioningError(string? error) => error switch
    {
        "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can provision tenants.",
        "OwnerAccountUnavailable" => "The selected owner must have an active account, phone number and PIN credential.",
        "SubscriptionPlanUnavailable" => "The selected plan is no longer active.",
        "PlanUserLimitExceeded" => "The selected plan user limit is lower than the number of tenant members required.",
        "PlanBuildingLimitExceeded" => "The selected buildings exceed this plan's building limit.",
        "TenantKeyAlreadyExists" => "This tenant key already exists.",
        "BuildingNotFound" => "One or more selected buildings no longer exist.",
        "BuildingAlreadyAssigned" => "One or more selected buildings are already assigned to another tenant.",
        "InvalidRequest" => "The submitted tenant details are invalid.",
        "InvalidTrialEndDate" => "Choose a future trial end date no more than one year away.",
        _ => "Tenant provisioning failed because of a data conflict. Review the selected records and try again."
    };
}
