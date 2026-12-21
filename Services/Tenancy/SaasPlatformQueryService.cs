using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Read-only platform queries behind the SaaS SuperAdmin workspace: the tenant portfolio,
/// tenant provisioning choices, tenant details and manual payment review data.
/// </summary>
public sealed class SaasPlatformQueryService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    /// <summary>Initializes a new instance of the <see cref="SaasPlatformQueryService"/> class.</summary>
    public SaasPlatformQueryService(IDbContextFactory<AppDbContext> dbFactory) => _dbFactory = dbFactory;

    /// <summary>Loads the tenant portfolio with building, membership and current subscription summaries.</summary>
    public async Task<SaasPlatformIndexVm> GetTenantOverviewAsync(CancellationToken cancellationToken = default)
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
                RawStatus = subscription.Status,
                subscription.TrialEndsAtUtc,
                subscription.CurrentPeriodEndUtc,
                subscription.GraceEndsAtUtc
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
                // Show the date that actually governs access, so the list and the
                // details page never disagree after a subscription extension.
                tenant.PeriodEndsAtUtc = current.RawStatus switch
                {
                    Data.Entities.SubscriptionStatus.Trial => current.TrialEndsAtUtc,
                    Data.Entities.SubscriptionStatus.PastDue => current.GraceEndsAtUtc ?? current.CurrentPeriodEndUtc,
                    _ => current.CurrentPeriodEndUtc
                };
            }
        }

        return new SaasPlatformIndexVm { Tenants = tenants };
    }

    /// <summary>Populates the active plan and unassigned-building choices for the tenant provisioning form.</summary>
    public async Task PopulateProvisionOptionsAsync(SaasTenantProvisionVm model, CancellationToken cancellationToken = default)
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

    /// <summary>Loads one tenant's details including buildings, members, subscriptions and recent audit events.</summary>
    public async Task<SaasTenantDetailsVm?> GetTenantDetailsAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var tenant = await db.Tenants.AsNoTracking().SingleOrDefaultAsync(item => item.TenantId == id, cancellationToken);
        if (tenant is null) return null;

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

        return new SaasTenantDetailsVm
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
        };
    }

    /// <summary>Lists up to 200 pending manual payments for platform review.</summary>
    public async Task<List<PlatformPaymentListItemVm>> GetPendingPaymentsAsync(CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await (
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
    }

    /// <summary>Loads one payment and its proof for platform review, or null when the payment does not exist.</summary>
    public async Task<PlatformPaymentReviewVm?> GetPaymentReviewAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await (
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
    }
}
