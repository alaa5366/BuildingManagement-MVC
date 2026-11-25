using System.Security.Claims;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Tenant-scoped billing, payment submission and private proof downloads.</summary>
[Authorize]
public sealed class TenantBillingController : Controller
{
    private readonly TenantBillingService _billing;
    private readonly ILogger<TenantBillingController> _logger;

    /// <summary>Initializes the tenant billing controller.</summary>
    public TenantBillingController(TenantBillingService billing, ILogger<TenantBillingController> logger)
    {
        _billing = billing;
        _logger = logger;
    }

    /// <summary>Displays the current tenant subscription and payment history.</summary>
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        if (!TryGetTenantActor(out var tenantId, out var accountId)) return Forbid();
        var summary = await _billing.GetBillingSummaryAsync(tenantId, accountId, cancellationToken);
        if (summary is null) return Forbid();

        return View(new TenantBillingIndexVm
        {
            TenantName = summary.TenantName,
            TenantKey = summary.TenantKey,
            TenantRole = summary.TenantRole,
            PlanName = summary.PlanName,
            SubscriptionStatus = summary.SubscriptionStatus,
            BillingCycle = summary.BillingCycle,
            MonthlyPrice = summary.MonthlyPrice,
            AnnualPrice = summary.AnnualPrice,
            QuarterlyPrice = summary.QuarterlyPrice,
            SemiAnnualPrice = summary.SemiAnnualPrice,
            CurrentPrice = summary.CurrentPrice,
            CurrencyCode = summary.CurrencyCode,
            PeriodStartUtc = summary.PeriodStartUtc,
            PeriodEndUtc = summary.PeriodEndUtc,
            TrialEndsAtUtc = summary.TrialEndsAtUtc,
            AvailablePlans = summary.AvailablePlans.Select(item => new TenantBillingPlanOptionVm
            {
                PlanId = item.PlanId, Name = item.Name, CurrencyCode = item.CurrencyCode,
                MonthlyPrice = item.MonthlyPrice, QuarterlyPrice = item.QuarterlyPrice,
                SemiAnnualPrice = item.SemiAnnualPrice, AnnualPrice = item.AnnualPrice
            }).ToList(),            Payments = summary.Payments.Select(item => new TenantPaymentSummaryVm
            {
                PaymentId = item.PaymentId,
                Amount = item.Amount,
                CurrencyCode = item.CurrencyCode,
                Method = item.Method.ToString(),
                BillingCycle = item.BillingCycle.ToString(),
                Status = item.Status.ToString(),
                ExternalReference = item.ExternalReference,
                SubmittedAtUtc = item.SubmittedAtUtc,
                ReviewedAtUtc = item.ReviewedAtUtc,
                PaymentProofId = item.PaymentProofId
            }).ToList()
        });
    }

    /// <summary>Submits a payment request; the amount and currency are derived from the selected plan on the server.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(11 * 1024 * 1024)]
    public async Task<IActionResult> SubmitPayment(
        TenantPaymentSubmissionVm model,
        CancellationToken cancellationToken)
    {
        if (!TryGetTenantActor(out var tenantId, out var accountId)) return Forbid();
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Select a billing cycle, payment method and valid proof file.";
            return RedirectToAction(nameof(Index));
        }

        var result = await _billing.SubmitPaymentAsync(
            tenantId, accountId, model.BillingCycle, model.Method,
            model.ExternalReference, model.ProofFile, cancellationToken);
        if (!result.Success)
        {
            TempData["Error"] = PaymentError(result.Error);
            return RedirectToAction(nameof(Index));
        }

        _logger.LogInformation("Tenant billing actor {AccountId} submitted payment {PaymentId}", accountId, result.PaymentId);
        TempData["Success"] = "Payment proof submitted. Your subscription will remain unchanged until the platform team approves it.";
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Starts a replacement subscription after cancellation; payment approval is still required before activation.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> StartNewSubscription(
        Guid planId, SubscriptionBillingCycle billingCycle, CancellationToken cancellationToken)
    {
        if (!TryGetTenantActor(out var tenantId, out var accountId)) return Forbid();
        var result = await _billing.StartNewSubscriptionAsync(
            tenantId, accountId, planId, billingCycle, cancellationToken);
        if (!result.Success)
        {
            TempData["Error"] = PaymentError(result.Error);
            return RedirectToAction(nameof(Index));
        }

        TempData["Success"] = "A replacement subscription was created. Submit payment proof; access remains read-only until platform approval.";
        return RedirectToAction(nameof(Index));
    }
    /// <summary>Downloads a payment proof only for its tenant members or a platform SuperAdmin.</summary>
    [HttpGet]
    public async Task<IActionResult> DownloadProof(Guid id, CancellationToken cancellationToken)
    {
        var tenantId = Guid.TryParse(User.FindFirstValue("tenant_id"), out var parsedTenant) ? parsedTenant : (Guid?)null;
        var accountId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedAccount) ? parsedAccount : (Guid?)null;
        var isPlatformSuperAdmin = User.IsInRole("superadmin");
        var proof = await _billing.GetProofDownloadAsync(id, tenantId, accountId, isPlatformSuperAdmin, cancellationToken);
        if (proof is null) return NotFound();

        Response.Headers.CacheControl = "no-store, no-cache, must-revalidate";
        Response.Headers.Pragma = "no-cache";
        Response.Headers.XContentTypeOptions = "nosniff";
        return PhysicalFile(proof.FilePath, proof.ContentType, proof.DownloadName);
    }

    private bool TryGetTenantActor(out Guid tenantId, out Guid accountId)
    {
        tenantId = Guid.Empty;
        accountId = Guid.Empty;
        return Guid.TryParse(User.FindFirstValue("tenant_id"), out tenantId) &&
            Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out accountId);
    }

    private static string PaymentError(string? error) => error switch
    {
        "BillingMembershipRequired" => "Only the tenant Owner or Billing Manager can submit payments.",
        "TenantUnavailable" => "The tenant is not currently available for billing.",
        "SubscriptionUnavailable" => "There is no payable subscription for this tenant.",
        "ReplacementSubscriptionNotAllowed" => "A new subscription can only be started after the previous subscription is cancelled.",
        "SubscriptionStartConflict" => "Another subscription operation is in progress. Reload and try again.",
        "PaymentAlreadyPending" => "A payment is already awaiting review for this subscription.",
        "DuplicateExternalReference" => "This payment reference has already been submitted.",
        "PlanUnavailable" => "The subscription plan could not be found.",
        "NoPaymentDue" => "The selected plan price is zero; no manual payment is due.",
        "InvalidProofFile" => "Upload a proof file no larger than 10 MB.",
        "UnsupportedProofFile" => "Only valid PNG, JPEG or PDF proof files are accepted.",
        "InvalidExternalReference" => "The external payment reference is too long.",
        _ => "The payment could not be submitted. Review the information and try again."
    };
}
