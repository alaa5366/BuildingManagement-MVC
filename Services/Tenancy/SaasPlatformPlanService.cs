using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Editor data prepared when starting a new plan version from an existing plan.</summary>
public sealed record SaasPlanCloneData(SaasPlanEditorVm Model, string SourcePlanCode);

/// <summary>
/// Reads and mutates the commercial subscription plan catalog shown in the SaaS SuperAdmin workspace.
/// </summary>
public sealed class SaasPlatformPlanService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;

    /// <summary>Initializes a new instance of the <see cref="SaasPlatformPlanService"/> class.</summary>
    public SaasPlatformPlanService(IDbContextFactory<AppDbContext> dbFactory) => _dbFactory = dbFactory;

    /// <summary>Loads the plan catalog with enabled features and subscription counts.</summary>
    public async Task<List<SaasPlanListItemVm>> GetPlansAsync(CancellationToken cancellationToken = default)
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

        return plans;
    }

    /// <summary>Builds the editor for a cloned plan version, or returns null when the source plan does not exist.</summary>
    public async Task<SaasPlanCloneData?> GetCloneEditorAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var plan = await db.SubscriptionPlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PlanId == id, cancellationToken);
        if (plan is null) return null;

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

        return new SaasPlanCloneData(model, plan.Code);
    }

    /// <summary>Returns whether a plan code is already in use.</summary>
    public async Task<bool> PlanCodeExistsAsync(string code, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        return await db.SubscriptionPlans.AsNoTracking()
            .AnyAsync(item => item.Code == code, cancellationToken);
    }

    /// <summary>Creates an immutable plan version and its feature rows in one serializable transaction.</summary>
    public async Task<SubscriptionPlanEntity> CreatePlanAsync(SaasPlanEditorVm model, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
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
        return plan;
    }

    /// <summary>Toggles a plan's availability for new provisioning, or returns null when the plan does not exist.</summary>
    public async Task<SubscriptionPlanEntity?> ToggleStatusAsync(Guid id, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var plan = await db.SubscriptionPlans.SingleOrDefaultAsync(item => item.PlanId == id, cancellationToken);
        if (plan is null) return null;

        plan.IsActive = !plan.IsActive;
        plan.UpdatedAtUtc = DateTime.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        return plan;
    }
}
