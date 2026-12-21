using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Subscription plan management for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Displays the platform subscription plan catalog.</summary>
    [HttpGet]
    public async Task<IActionResult> Plans(CancellationToken cancellationToken)
        => View(await _plans.GetPlansAsync(cancellationToken));

    /// <summary>Displays the new plan form.</summary>
    [HttpGet]
    public IActionResult CreatePlan() => View(new SaasPlanEditorVm { Features = PlanFeatureCatalog.All.Select(item => new SaasPlanFeatureEditorVm { FeatureKey = item.Key, Name = item.Name, Description = item.Description }).ToList() });

    /// <summary>Starts a new plan version by copying an existing plan without changing current subscribers.</summary>
    [HttpGet]
    public async Task<IActionResult> ClonePlan(Guid id, CancellationToken cancellationToken)
    {
        var clone = await _plans.GetCloneEditorAsync(id, cancellationToken);
        if (clone is null) return NotFound();

        ViewBag.SourcePlan = clone.SourcePlanCode;
        return View("CreatePlan", clone.Model);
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

        if (ModelState.IsValid && await _plans.PlanCodeExistsAsync(model.Code, cancellationToken))
            ModelState.AddModelError(nameof(model.Code), "This plan code already exists.");

        if (!ModelState.IsValid)
            return View(model);

        var plan = await _plans.CreatePlanAsync(model, cancellationToken);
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
        var plan = await _plans.ToggleStatusAsync(id, cancellationToken);
        if (plan is null) return NotFound();

        await _audit.LogAsync(plan.IsActive ? "saas.plan.activated" : "saas.plan.deactivated",
            userId: CurrentActorId, userRole: "superadmin",
            metadata: new { plan.PlanId, plan.Code, plan.IsActive });
        TempData["Success"] = plan.IsActive
            ? $"Plan {plan.Code} is available for new tenants."
            : $"Plan {plan.Code} is no longer available for new tenants; existing subscriptions are unchanged.";
        return RedirectToAction(nameof(Plans));
    }

}
