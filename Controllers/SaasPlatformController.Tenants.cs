using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Tenant provisioning and status management for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Displays tenant provisioning choices, including only currently unassigned buildings.</summary>
    [HttpGet]
    public async Task<IActionResult> CreateTenant(CancellationToken cancellationToken)
    {
        var model = new SaasTenantProvisionVm();
        await _queries.PopulateProvisionOptionsAsync(model, cancellationToken);
        return View(model);
    }

    /// <summary>Creates a tenant, owner membership, trial, license and explicitly selected building assignments.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreateTenant(SaasTenantProvisionVm model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            await _queries.PopulateProvisionOptionsAsync(model, cancellationToken);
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
            await _queries.PopulateProvisionOptionsAsync(model, cancellationToken);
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
        var model = await _queries.GetTenantDetailsAsync(id, cancellationToken);
        return model is null ? NotFound() : View(model);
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
}
