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

/// <summary>Payments and billing review for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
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
}
