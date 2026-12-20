using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Controllers;

/// <summary>Platform SuperAdmin workspace for SaaS plans, tenant provisioning and tenant oversight.</summary>
[Authorize(Roles = "superadmin")]
public sealed partial class SaasPlatformController : Controller
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly TenantProvisioningService _provisioning;
    private readonly TenantBillingService _billing;
    private readonly TenantMembershipManagementService _memberships;
    private readonly TenantPlatformStatusService _tenantStatus;
    private readonly TenantSubscriptionAdministrationService _subscriptionAdministration;
    private readonly IAuditLogger _audit;
    private readonly ILogger<SaasPlatformController> _logger;

    /// <summary>Initializes the SaaS platform controller.</summary>
    public SaasPlatformController(
        IDbContextFactory<AppDbContext> dbFactory,
        TenantProvisioningService provisioning,
        TenantBillingService billing,
        TenantMembershipManagementService memberships,
        TenantPlatformStatusService tenantStatus,
        TenantSubscriptionAdministrationService subscriptionAdministration,
        IAuditLogger audit,
        ILogger<SaasPlatformController> logger)
    {
        _dbFactory = dbFactory;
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
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenants = await db.Tenants.AsNoTracking()
            .OrderByDescending(item => item.CreatedAtUtc)
            .Select(item => new SaasTenantListItemVm
            {
                TenantId = item.TenantId,
                TenantKey = item.TenantKey,
                Name = item.Name,
                Status = item.Status.ToString(),
                CreatedAtUtc = item.CreatedAtUtc
            }).ToListAsync(cancellationToken);

        var buildingCounts = await db.Buildings.AsNoTracking()
            .Where(item => item.TenantId != null)
            .GroupBy(item => item.TenantId!.Value)
            .Select(group => new { TenantId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TenantId, item => item.Count, cancellationToken);
        var membershipCounts = await db.TenantMemberships.AsNoTracking()
            .GroupBy(item => item.TenantId)
            .Select(group => new { TenantId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.TenantId, item => item.Count, cancellationToken);
        var subscriptions = await (
            from subscription in db.Subscriptions.AsNoTracking()
            join plan in db.SubscriptionPlans.AsNoTracking() on subscription.PlanId equals plan.PlanId
            orderby subscription.CreatedAtUtc descending, subscription.SubscriptionId descending
            select new
            {
                subscription.TenantId,
                Status = subscription.Status.ToString(),
                PlanName = plan.Name,
                subscription.TrialEndsAtUtc
            }).ToListAsync(cancellationToken);

        foreach (var tenant in tenants)
        {
            tenant.BuildingCount = buildingCounts.GetValueOrDefault(tenant.TenantId);
            tenant.MembershipCount = membershipCounts.GetValueOrDefault(tenant.TenantId);
            var current = subscriptions.FirstOrDefault(item => item.TenantId == tenant.TenantId);
            if (current is not null)
            {
                tenant.SubscriptionStatus = current.Status;
                tenant.PlanName = current.PlanName;
                tenant.TrialEndsAtUtc = current.TrialEndsAtUtc;
            }
        }

        return View(new SaasPlatformIndexVm { Tenants = tenants });
    }

    private string? CurrentActorId => User.FindFirstValue(ClaimTypes.NameIdentifier);

    private async Task PopulateProvisionOptionsAsync(SaasTenantProvisionVm model, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        model.PlanOptions = await db.SubscriptionPlans.AsNoTracking()
            .Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new SelectListItem(
                $"{item.Code} — {item.Name} ({item.CurrencyCode} {item.MonthlyPrice:N2}/month; {item.CurrencyCode} {item.QuarterlyPrice:N2}/quarter; {item.CurrencyCode} {item.SemiAnnualPrice:N2}/6 months; {item.CurrencyCode} {item.AnnualPrice:N2}/year)",
                item.PlanId.ToString("D"), item.PlanId == model.PlanId))
            .ToListAsync(cancellationToken);

        model.OwnerOptions = new();

        model.BuildingOptions = await db.Buildings.AsNoTracking()
            .Where(item => item.TenantId == null)
            .OrderBy(item => item.BuildingNumber)
            .Select(item => new SelectListItem(
                $"{item.BuildingNumber} — {item.Name}",
                item.Id, model.BuildingIds.Contains(item.Id)))
            .ToListAsync(cancellationToken);
    }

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
