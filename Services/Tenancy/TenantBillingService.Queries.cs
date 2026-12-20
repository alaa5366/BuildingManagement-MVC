using System.Data;
using System.Security.Cryptography;
using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Tenant billing summary queries.</summary>
public sealed partial class TenantBillingService
{

    /// <summary>Loads read-only billing data for active tenant members; payment submission and proof access remain restricted to billing roles.</summary>
    public async Task<TenantBillingSummary?> GetBillingSummaryAsync(
        Guid tenantId, Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var membership = await db.TenantMemberships.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.AccountId == accountId &&
                item.Status == TenantMembershipStatus.Active &&
                (item.Role == TenantMembershipRole.Owner || item.Role == TenantMembershipRole.Administrator || item.Role == TenantMembershipRole.BillingManager),
                cancellationToken);
        if (membership is null) return null;

        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
        if (tenant is null) return null;

        var subscription = await db.Subscriptions.AsNoTracking()
             .Where(item => item.TenantId == tenantId)
            .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null) return null;

        var plan = await db.SubscriptionPlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PlanId == subscription.PlanId, cancellationToken);
        if (plan is null) return null;

        var payments = await (
            from payment in db.ManualPayments.AsNoTracking()
            join proof in db.PaymentProofs.AsNoTracking() on payment.PaymentId equals proof.PaymentId into proofRows
            from proof in proofRows.DefaultIfEmpty()
            where payment.TenantId == tenantId
            orderby payment.SubmittedAtUtc descending
            select new TenantPaymentSummary(
                payment.PaymentId, payment.Amount, payment.CurrencyCode, payment.Method,
                payment.RequestedBillingCycle, payment.Status, payment.ExternalReference,
                payment.SubmittedAtUtc, payment.ReviewedAtUtc,
                proof == null || (membership.Role != TenantMembershipRole.Owner && membership.Role != TenantMembershipRole.BillingManager)
                    ? null : (Guid?)proof.PaymentProofId))
            .Take(50).ToListAsync(cancellationToken);

        var currentPrice = subscription.PriceAmount;

        var availablePlans = await db.SubscriptionPlans.AsNoTracking()
            .Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new TenantBillingPlanOption(item.PlanId, item.Name, item.CurrencyCode, item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice))
            .ToListAsync(cancellationToken);

        return new TenantBillingSummary(
            tenant.TenantId, tenant.Name, tenant.TenantKey, membership.Role.ToString(),
            subscription.Status, subscription.BillingCycle, plan.Name,
            plan.MonthlyPrice, plan.AnnualPrice, plan.QuarterlyPrice, plan.SemiAnnualPrice, currentPrice,
            subscription.CurrencyCode, subscription.CurrentPeriodStartUtc,
            subscription.CurrentPeriodEndUtc, subscription.TrialEndsAtUtc, payments, availablePlans);
    }

    private static decimal GetCyclePrice(SubscriptionPlanEntity plan, SubscriptionBillingCycle cycle) => cycle switch {
        SubscriptionBillingCycle.Monthly => plan.MonthlyPrice,
        SubscriptionBillingCycle.Quarterly => plan.QuarterlyPrice,
        SubscriptionBillingCycle.SemiAnnual => plan.SemiAnnualPrice,
        SubscriptionBillingCycle.Annual => plan.AnnualPrice,
        _ => 0m
    };

    /// <summary>Returns a payment proof only when the caller is its tenant member or a platform SuperAdmin.</summary>
    public async Task<PaymentProofDownload?> GetProofDownloadAsync(
        Guid paymentProofId,
        Guid? tenantId,
        Guid? accountId,
        bool isPlatformSuperAdmin,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var proof = await (
            from item in db.PaymentProofs.AsNoTracking()
            join payment in db.ManualPayments.AsNoTracking() on item.PaymentId equals payment.PaymentId
            where item.PaymentProofId == paymentProofId &&
                (isPlatformSuperAdmin || (tenantId.HasValue && accountId.HasValue &&
                    payment.TenantId == tenantId.Value &&
                    db.Tenants.Any(tenant => tenant.TenantId == tenantId.Value && tenant.Status == TenantStatus.Active) &&
                    db.TenantMemberships.Any(member => member.TenantId == tenantId.Value &&
                        member.AccountId == accountId.Value && member.Status == TenantMembershipStatus.Active &&
                        (member.Role == TenantMembershipRole.Owner || member.Role == TenantMembershipRole.BillingManager))))
            select new { item.StorageKey, item.ContentType, item.OriginalFileName })
            .SingleOrDefaultAsync(cancellationToken);
        if (proof is null) return null;
        var path = ResolveStoragePath(proof.StorageKey);
        if (!File.Exists(path)) return null;
        return new PaymentProofDownload(path, proof.ContentType, proof.OriginalFileName);
    }
}
