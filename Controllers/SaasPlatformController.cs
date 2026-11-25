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
public sealed class SaasPlatformController : Controller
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

    /// <summary>Displays the platform subscription plan catalog.</summary>
    [HttpGet]
    public async Task<IActionResult> Plans(CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var plans = await db.SubscriptionPlans.AsNoTracking()
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new SaasPlanListItemVm
            {
                PlanId = item.PlanId,
                Code = item.Code,
                Name = item.Name,
                CurrencyCode = item.CurrencyCode,
                MonthlyPrice = item.MonthlyPrice,
                AnnualPrice = item.AnnualPrice,
                QuarterlyPrice = item.QuarterlyPrice,
                SemiAnnualPrice = item.SemiAnnualPrice,
                MaxBuildings = item.MaxBuildings,
                MaxUsers = item.MaxUsers,
                IsActive = item.IsActive
            }).ToListAsync(cancellationToken);

        var featureRows = await db.PlanFeatures.AsNoTracking()
            .Where(item => item.IsEnabled)
            .Join(db.SubscriptionPlans.AsNoTracking(), feature => feature.PlanId, plan => plan.PlanId,
                (feature, plan) => new { plan.PlanId, feature.FeatureKey })
            .ToListAsync(cancellationToken);
        foreach (var plan in plans)
            plan.EnabledFeatures = featureRows.Where(item => item.PlanId == plan.PlanId)
                .Select(item => item.FeatureKey).OrderBy(item => item).ToList();
        var counts = await db.Subscriptions.AsNoTracking()
            .GroupBy(item => item.PlanId)
            .Select(group => new { PlanId = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.PlanId, item => item.Count, cancellationToken);
        foreach (var plan in plans)
            plan.SubscriptionCount = counts.GetValueOrDefault(plan.PlanId);

        return View(plans);
    }

    /// <summary>Displays the new plan form.</summary>
    [HttpGet]
    public IActionResult CreatePlan() => View(new SaasPlanEditorVm { Features = PlanFeatureCatalog.All.Select(item => new SaasPlanFeatureEditorVm { FeatureKey = item.Key, Name = item.Name, Description = item.Description }).ToList() });

    /// <summary>Starts a new plan version by copying an existing plan without changing current subscribers.</summary>
    [HttpGet]
    public async Task<IActionResult> ClonePlan(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var plan = await db.SubscriptionPlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PlanId == id, cancellationToken);
        if (plan is null) return NotFound();

        var stem = plan.Code.Length > 27 ? plan.Code[..27] : plan.Code;
        var candidate = $"{stem}-V2";
        var version = 2;
        while (await db.SubscriptionPlans.AsNoTracking().AnyAsync(item => item.Code == candidate, cancellationToken))
        {
            version++;
            var suffix = $"-V{version}";
            var availableStem = plan.Code.Length > 32 - suffix.Length ? plan.Code[..(32 - suffix.Length)] : plan.Code;
            candidate = availableStem + suffix;
        }

        var features = await db.PlanFeatures.AsNoTracking()
            .Where(item => item.PlanId == id)
            .ToDictionaryAsync(item => item.FeatureKey, cancellationToken);
        var model = new SaasPlanEditorVm
        {
            Code = candidate,
            Name = plan.Name.Length > 90 ? plan.Name[..90] + " (copy)" : plan.Name + " (copy)",
            CurrencyCode = plan.CurrencyCode,
            MonthlyPrice = plan.MonthlyPrice,
            AnnualPrice = plan.AnnualPrice,
            QuarterlyPrice = plan.QuarterlyPrice,
            SemiAnnualPrice = plan.SemiAnnualPrice,
            MaxBuildings = plan.MaxBuildings,
            MaxUsers = plan.MaxUsers,
            SortOrder = plan.SortOrder,
            Features = PlanFeatureCatalog.All.Select(definition => new SaasPlanFeatureEditorVm
            {
                FeatureKey = definition.Key,
                Name = definition.Name,
                Description = definition.Description,
                IsEnabled = features.TryGetValue(definition.Key, out var feature) && feature.IsEnabled,
                LimitValue = definition.SupportsLimit && features.TryGetValue(definition.Key, out feature)
                    ? feature.LimitValue : null
            }).ToList()
        };

        ViewBag.SourcePlan = plan.Code;
        return View("CreatePlan", model);
    }
    /// <summary>Creates a new immutable commercial plan version.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePlan(SaasPlanEditorVm model, CancellationToken cancellationToken)
    {
        model.Code = (model.Code ?? "").Trim().ToUpperInvariant();
        model.Name = (model.Name ?? "").Trim();
        model.CurrencyCode = (model.CurrencyCode ?? "").Trim().ToUpperInvariant();
        // Feature keys and descriptions are server-owned; ignore client-supplied catalog metadata.
        model.Features = PlanFeatureCatalog.All.Select(definition =>
        {
            var submitted = model.Features?.FirstOrDefault(item => item.FeatureKey == definition.Key);
            return new SaasPlanFeatureEditorVm
            {
                FeatureKey = definition.Key,
                Name = definition.Name,
                Description = definition.Description,
                IsEnabled = submitted?.IsEnabled == true,
                LimitValue = definition.SupportsLimit ? submitted?.LimitValue : null
            };
        }).ToList();
        if (model.AnnualPrice > 0 && model.MonthlyPrice > 0 &&
            model.AnnualPrice > model.MonthlyPrice * 12)
            ModelState.AddModelError(nameof(model.AnnualPrice), "Annual price must not exceed twelve monthly payments.");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        if (ModelState.IsValid && await db.SubscriptionPlans.AsNoTracking()
            .AnyAsync(item => item.Code == model.Code, cancellationToken))
            ModelState.AddModelError(nameof(model.Code), "This plan code already exists.");

        if (!ModelState.IsValid)
            return View(model);

        await using var transaction = await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken);
        var now = DateTime.UtcNow;
        var plan = new SubscriptionPlanEntity
        {
            PlanId = Guid.NewGuid(),
            Code = model.Code,
            Name = model.Name,
            CurrencyCode = model.CurrencyCode,
            MonthlyPrice = model.MonthlyPrice,
            AnnualPrice = model.AnnualPrice,
            QuarterlyPrice = model.QuarterlyPrice,
            SemiAnnualPrice = model.SemiAnnualPrice,
            MaxBuildings = model.MaxBuildings,
            MaxUsers = model.MaxUsers,
            SortOrder = model.SortOrder,
            IsActive = true,
            CreatedAtUtc = now
        };
        db.SubscriptionPlans.Add(plan);
        db.PlanFeatures.AddRange(model.Features.Select(item => new PlanFeatureEntity
        {
            PlanFeatureId = Guid.NewGuid(),
            PlanId = plan.PlanId,
            FeatureKey = item.FeatureKey,
            IsEnabled = item.IsEnabled,
            LimitValue = item.LimitValue
        }));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        await _audit.LogAsync("saas.plan.created", userId: CurrentActorId, userRole: "superadmin",
            metadata: new { plan.PlanId, plan.Code, plan.CurrencyCode, plan.MonthlyPrice, plan.QuarterlyPrice, plan.SemiAnnualPrice, plan.AnnualPrice, plan.MaxBuildings, plan.MaxUsers });
        TempData["Success"] = $"Plan {plan.Code} created.";
        return RedirectToAction(nameof(Plans));
    }

    /// <summary>Activates or deactivates a plan for new tenant provisioning.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TogglePlanStatus(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var plan = await db.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == id, cancellationToken);
        if (plan is null) return NotFound();

        plan.IsActive = !plan.IsActive;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await _audit.LogAsync(plan.IsActive ? "saas.plan.activated" : "saas.plan.deactivated",
            userId: CurrentActorId, userRole: "superadmin",
            metadata: new { plan.PlanId, plan.Code, plan.IsActive });
        TempData["Success"] = plan.IsActive
            ? $"Plan {plan.Code} is available for new tenants."
            : $"Plan {plan.Code} is no longer available for new tenants; existing subscriptions are unchanged.";
        return RedirectToAction(nameof(Plans));
    }

    /// <summary>Displays tenant provisioning choices, including only currently unassigned buildings.</summary>
    [HttpGet]
    public async Task<IActionResult> CreateTenant(CancellationToken cancellationToken)
    {
        var model = new SaasTenantProvisionVm();
        await PopulateProvisionOptionsAsync(model, cancellationToken);
        return View(model);
    }

    /// <summary>Creates a tenant, owner membership, trial, license and explicitly selected building assignments.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTenant(SaasTenantProvisionVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await PopulateProvisionOptionsAsync(model, cancellationToken);
            return View(model);
        }

        if (!Guid.TryParse(CurrentActorId, out var actorId))
            return Forbid();

        var result = await _provisioning.ProvisionAsync(actorId, new TenantProvisioningRequest
        {
            TenantKey = model.TenantKey,
            Name = model.Name,
            OwnerAccountId = model.OwnerAccountId!.Value,
            PlanId = model.PlanId!.Value,
            StartTrial = model.StartTrial,
            TrialDays = model.TrialDays,
            TrialEndDateUtc = model.TrialEndDateUtc,
            BuildingIds = model.BuildingIds,
            CorrelationId = HttpContext.TraceIdentifier
        }, cancellationToken);

        if (!result.Success || !result.TenantId.HasValue)
        {
            ModelState.AddModelError(string.Empty, ProvisioningError(result.Error));
            await PopulateProvisionOptionsAsync(model, cancellationToken);
            return View(model);
        }

        _logger.LogInformation("Platform actor {ActorId} provisioned tenant {TenantId}", actorId, result.TenantId);
        TempData["Success"] = model.StartTrial ? "Tenant created with the selected free trial." : "Tenant created without a trial. Payment approval is required before access is activated.";

        return RedirectToAction(nameof(Details), new { id = result.TenantId.Value });
    }

    /// <summary>Displays one tenant's memberships, buildings, subscription and tenant audit history.</summary>
    [HttpGet]
    public async Task<IActionResult> Details(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(item => item.TenantId == id, cancellationToken);
        if (tenant is null) return NotFound();

        var buildings = await db.Buildings.AsNoTracking()
            .Where(item => item.TenantId == id)
            .OrderBy(item => item.BuildingNumber)
            .Select(item => $"{item.BuildingNumber} — {item.Name}")
            .ToListAsync(cancellationToken);
        var members = await (
            from membership in db.TenantMemberships.AsNoTracking()
            join account in db.UserAccounts.AsNoTracking() on membership.AccountId equals account.AccountId
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where membership.TenantId == id
            orderby person.DisplayName
            select new SaasTenantMemberVm
            {
                MembershipId = membership.MembershipId,
                AccountId = account.AccountId,
                DisplayName = person.DisplayName,
                Email = account.NormalizedEmail ?? person.PrimaryEmail,
                Phone = person.PrimaryPhone,
                Role = membership.Role,
                Status = membership.Status,
                CreatedAtUtc = membership.CreatedAtUtc
            }).ToListAsync(cancellationToken);

        var membershipRoleOptions = Enum.GetValues<TenantMembershipRole>()
            .Select(role => new SelectListItem(role.ToString(), ((byte)role).ToString()))
            .ToList();
        var subscriptions = await (
            from subscription in db.Subscriptions.AsNoTracking()
            join plan in db.SubscriptionPlans.AsNoTracking() on subscription.PlanId equals plan.PlanId
            where subscription.TenantId == id
            orderby subscription.CreatedAtUtc descending, subscription.SubscriptionId descending
            select new SaasTenantSubscriptionVm
            {
                PlanName = plan.Name,
                Status = subscription.Status,
                BillingCycle = subscription.BillingCycle,
                PriceAmount = subscription.PriceAmount,
                CurrencyCode = subscription.CurrencyCode,
                CurrentPeriodEndUtc = subscription.CurrentPeriodEndUtc
            }).ToListAsync(cancellationToken);
        var auditEvents = await db.TenantAuditEvents.AsNoTracking()
            .Where(item => item.TenantId == id)
            .OrderByDescending(item => item.OccurredAtUtc)
            .Take(100)
            .Select(item => $"{item.OccurredAtUtc:yyyy-MM-dd HH:mm:ss} UTC — {item.EventType} — {item.ResourceType} {item.ResourceReference}")
            .ToListAsync(cancellationToken);

        return View(new SaasTenantDetailsVm
        {
            TenantId = tenant.TenantId,
            TenantKey = tenant.TenantKey,
            Name = tenant.Name,
            Status = tenant.Status.ToString(),
            CreatedAtUtc = tenant.CreatedAtUtc,
            Buildings = buildings,
            Members = members,
            AvailableMemberOptions = new(),
            MembershipRoleOptions = membershipRoleOptions,
            Subscriptions = subscriptions,
            AuditEvents = auditEvents
        });
    }

    /// <summary>Extends one or more tenant subscriptions and synchronizes their server-side licenses.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExtendSubscriptions(List<Guid> tenantIds, int days, string? reason, Guid? returnTenantId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _subscriptionAdministration.ExtendAsync(
            actorId, tenantIds, days, reason, HttpContext.TraceIdentifier, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Subscription term extended for {result.ExtendedCount} tenant(s) by {days} day(s)."
            : result.Error switch
            {
                "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can extend subscription terms.",
                "TenantUnavailable" => "One or more selected tenants are unavailable.",
                "SubscriptionUnavailable" => "One or more tenants do not have an extendable subscription.",
                "LicenseRevoked" => "A revoked license cannot be reactivated by extending a subscription.",
                "InvalidRequest" => "Select 1-100 tenants, choose 1-3650 days, and provide a reason of 10-500 characters.",
                "ConcurrencyConflict" => "A subscription changed concurrently. Reload and retry after reviewing it.",
                _ => "The subscription extension could not be saved."
            };
        return returnTenantId.HasValue ? RedirectToAction(nameof(Details), new { id = returnTenantId.Value }) : RedirectToAction(nameof(Index));
    }

    /// <summary>Suspends or reactivates a tenant without deleting customer data or memberships.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetTenantStatus(
        Guid tenantId, TenantStatus status, string? reason, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _tenantStatus.SetStatusAsync(
            actorId, tenantId, status, reason, HttpContext.TraceIdentifier, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Tenant status changed to {result.Status}. All tenant data and memberships were preserved."
            : TenantStatusError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    private static string TenantStatusError(string? error) => error switch
    {
        "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can change tenant status.",
        "TenantNotFound" => "The tenant was not found.",
        "TenantArchived" => "Archived tenants cannot be reactivated through this workflow.",
        "TenantNotReady" => "The tenant has not completed provisioning.",
        "AlreadyInRequestedState" => "The tenant is already in the requested state.",
        "ReasonRequired" => "Enter a reason of at least 10 characters (maximum 500).",
        "InvalidTenantStatus" => "Only Active and Suspended are supported here.",
        "TenantConcurrencyConflict" => "Another platform operator changed this tenant. Reload and review its current state.",
        _ => "The tenant status change could not be saved. No data was deleted."
    };
    /// <summary>Adds or reactivates an existing canonical account as a tenant member.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(Guid tenantId, Guid accountId, TenantMembershipRole role, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.AddOrReactivateAsync(actorId, tenantId, accountId, role, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Tenant membership added or reactivated. Existing building/apartment roles were not changed."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    /// <summary>Changes one tenant membership role without modifying its building-scoped roles.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMemberRole(Guid tenantId, Guid membershipId, TenantMembershipRole role, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.UpdateRoleAsync(actorId, membershipId, role, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Tenant membership role updated. Building/apartment roles remain unchanged."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    /// <summary>Suspends or revokes one tenant membership; the last active Owner is protected.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMemberStatus(Guid tenantId, Guid membershipId, TenantMembershipStatus status, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.SetStatusAsync(actorId, membershipId, status, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Tenant membership status changed to {status}."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    private static string MembershipError(string? error) => error switch
    {
        "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can manage tenant memberships.",
        "TenantUnavailable" => "The tenant is not active.",
        "AccountUnavailable" => "Select an active canonical account with a valid phone number and PIN credential.",
        "MembershipAlreadyActive" => "This account is already an active member of the tenant.",
        "MembershipNotFound" => "The tenant membership was not found.",
        "LastActiveOwnerRequired" => "A tenant must retain at least one active Owner.",
        "InvalidMembershipRole" => "The selected tenant membership role is invalid.",
        "InvalidMembershipStatus" => "Only Suspended or Revoked membership states can be set here.",
        _ => "The tenant membership change could not be saved."
    };
    /// <summary>Lists pending manual payments for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> Payments(CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var payments = await (
            from payment in db.ManualPayments.AsNoTracking()
            join tenant in db.Tenants.AsNoTracking() on payment.TenantId equals tenant.TenantId
            join proof in db.PaymentProofs.AsNoTracking() on payment.PaymentId equals proof.PaymentId into proofRows
            from proof in proofRows.DefaultIfEmpty()
            where payment.Status == ManualPaymentStatus.PendingReview
            orderby payment.SubmittedAtUtc
            select new PlatformPaymentListItemVm
            {
                PaymentId = payment.PaymentId,
                TenantName = tenant.Name,
                TenantKey = tenant.TenantKey,
                Amount = payment.Amount,
                CurrencyCode = payment.CurrencyCode,
                Method = payment.Method.ToString(),
                BillingCycle = payment.RequestedBillingCycle.ToString(),
                ExternalReference = payment.ExternalReference,
                SubmittedAtUtc = payment.SubmittedAtUtc,
                PaymentProofId = proof == null ? null : (Guid?)proof.PaymentProofId
            }).Take(200).ToListAsync(cancellationToken);
        return View(payments);
    }

    /// <summary>Displays one pending payment and its private proof.</summary>
    [HttpGet]
    public async Task<IActionResult> ReviewPayment(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var payment = await (
            from item in db.ManualPayments.AsNoTracking()
            join tenant in db.Tenants.AsNoTracking() on item.TenantId equals tenant.TenantId
            join proof in db.PaymentProofs.AsNoTracking() on item.PaymentId equals proof.PaymentId into proofRows
            from proof in proofRows.DefaultIfEmpty()
            where item.PaymentId == id
            select new PlatformPaymentReviewVm
            {
                PaymentId = item.PaymentId,
                TenantId = item.TenantId,
                TenantName = tenant.Name,
                TenantKey = tenant.TenantKey,
                Amount = item.Amount,
                CurrencyCode = item.CurrencyCode,
                Method = item.Method.ToString(),
                BillingCycle = item.RequestedBillingCycle.ToString(),
                ExternalReference = item.ExternalReference,
                SubmittedAtUtc = item.SubmittedAtUtc,
                PaymentProofId = proof == null ? null : (Guid?)proof.PaymentProofId
            }).SingleOrDefaultAsync(cancellationToken);
        if (payment is null) return NotFound();
        return View(payment);
    }

    /// <summary>Approves or rejects a pending payment using the atomic billing service.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ReviewPayment(Guid id, bool approve, string? reviewNotes, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _billing.ReviewPaymentAsync(id, actorId, approve, reviewNotes, cancellationToken);
        if (!result.Success)
        {
            TempData["Error"] = result.Error switch
            {
                "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can review payments.",
                "PaymentNotFound" => "The payment was not found.",
                "PaymentAlreadyReviewed" => "This payment has already been reviewed.",
                "TenantUnavailable" => "The tenant is not active; payment approval was not applied.",
                "SubscriptionUnavailable" => "The subscription cannot be renewed; payment approval was not applied.",
                "LicenseUnavailable" => "The license is revoked or missing; payment approval was not applied.",
                _ => "The payment review could not be completed. No partial activation was applied."
            };
            return RedirectToAction(nameof(ReviewPayment), new { id });
        }

        TempData["Success"] = approve
            ? "Payment approved. Subscription and license were activated or renewed atomically."
            : "Payment rejected. The subscription and license were not changed.";
        return RedirectToAction(nameof(Payments));
    }

    /// <summary>Downloads a payment proof for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> DownloadPaymentProof(Guid id, CancellationToken cancellationToken)
    {
        var proof = await _billing.GetProofDownloadAsync(id, null, null, true, cancellationToken);
        if (proof is null) return NotFound();
        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(proof.FilePath, proof.ContentType, proof.DownloadName);
    }
    /// <summary>Lists customer demo requests for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> DemoRequests(DemoRequestStatus? status, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var query = db.DemoRequests.AsNoTracking();
        if (status.HasValue && Enum.IsDefined(status.Value))
            query = query.Where(item => item.Status == status.Value);

        var statusCounts = await db.DemoRequests.AsNoTracking()
            .GroupBy(item => item.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        var requests = await query
            .OrderBy(item => item.Status)
            .ThenByDescending(item => item.SubmittedAtUtc)
            .Take(250)
            .Select(item => new DemoRequestAdminItemVm
            {
                DemoRequestId = item.DemoRequestId,
                Name = item.Name,
                Organization = item.Organization,
                Email = item.Email,
                Phone = item.Phone,
                BuildingCountRange = item.BuildingCountRange,
                Message = item.Message,
                Status = item.Status,
                SubmittedAtUtc = item.SubmittedAtUtc,
                RowVersion = item.RowVersion
            }).ToListAsync(cancellationToken);

        return View(new DemoRequestAdminIndexVm { StatusFilter = status, StatusCounts = statusCounts, Requests = requests });
    }

    /// <summary>Updates the review state of one demo request without deleting its original submission.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDemoRequestStatus(Guid id, DemoRequestStatus status, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(status))
        {
            TempData["Error"] = "The selected demo request status is invalid.";
            return RedirectToAction(nameof(DemoRequests));
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var request = await db.DemoRequests.SingleOrDefaultAsync(item => item.DemoRequestId == id, cancellationToken);
        if (request is null) return NotFound();

        request.Status = status;
        request.UpdatedAtUtc = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = "This request changed while you were reviewing it. Reload the list and try again.";
            return RedirectToAction(nameof(DemoRequests));
        }

        await _audit.LogAsync("saas.demo-request.status-updated", userId: CurrentActorId, userRole: "superadmin",
            metadata: new { request.DemoRequestId, Status = request.Status.ToString() });
        TempData["Success"] = "Demo request status updated.";
        return RedirectToAction(nameof(DemoRequests));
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
