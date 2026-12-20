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

/// <summary>Subscription plan management for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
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

}
