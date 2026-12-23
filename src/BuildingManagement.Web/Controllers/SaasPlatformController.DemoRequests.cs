using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Demo request handling for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Lists customer demo requests for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> DemoRequests(DemoRequestStatus? status, CancellationToken cancellationToken)
        => View(await _demoRequests.GetAdminIndexAsync(status, cancellationToken));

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

        var result = await _demoRequests.UpdateStatusAsync(id, status, cancellationToken);
        if (result.Outcome == DemoRequestStatusUpdateOutcome.NotFound) return NotFound();
        if (result.Outcome == DemoRequestStatusUpdateOutcome.ConcurrencyConflict)
        {
            TempData["Error"] = "This request changed while you were reviewing it. Reload the list and try again.";
            return RedirectToAction(nameof(DemoRequests));
        }

        var request = result.Request!;
        await _audit.LogAsync("saas.demo-request.status-updated", userId: CurrentActorId, userRole: "superadmin",
            metadata: new { request.DemoRequestId, Status = request.Status.ToString() });
        TempData["Success"] = "Demo request status updated.";
        return RedirectToAction(nameof(DemoRequests));
    }

}
