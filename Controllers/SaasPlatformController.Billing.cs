using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Payments and billing review for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Lists pending manual payments for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> Payments(CancellationToken cancellationToken)
        => View(await _queries.GetPendingPaymentsAsync(cancellationToken));

    /// <summary>Displays one pending payment and its private proof.</summary>
    [HttpGet]
    public async Task<IActionResult> ReviewPayment(Guid id, CancellationToken cancellationToken)
    {
        var payment = await _queries.GetPaymentReviewAsync(id, cancellationToken);
        return payment is null ? NotFound() : View(payment);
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
