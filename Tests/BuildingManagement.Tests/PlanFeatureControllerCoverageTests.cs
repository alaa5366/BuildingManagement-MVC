using System.Reflection;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>Guards the commercial feature catalog against modules that are not protected by a plan gate.</summary>
public sealed class PlanFeatureControllerCoverageTests
{
    [Fact]
    public void Every_catalog_feature_is_enforced_by_at_least_one_controller_or_action()
    {
        var assembly = typeof(PlanFeatureCatalog).Assembly;
        var coveredKeys = assembly.GetTypes()
            .Where(type => !type.IsAbstract && typeof(Controller).IsAssignableFrom(type))
            .SelectMany(type => type.GetCustomAttributes<PlanFeatureAttribute>(inherit: true)
                .Concat(type.GetMethods(BindingFlags.Instance | BindingFlags.Public)
                    .SelectMany(method => method.GetCustomAttributes<PlanFeatureAttribute>(inherit: true))))
            .Select(attribute => attribute.Arguments?.FirstOrDefault() as string)
            .Where(key => !string.IsNullOrWhiteSpace(key))
            .ToHashSet(StringComparer.Ordinal);

        var missingKeys = PlanFeatureCatalog.All
            .Select(feature => feature.Key)
            .Where(key => !coveredKeys.Contains(key))
            .OrderBy(key => key, StringComparer.Ordinal)
            .ToArray();

        Assert.True(missingKeys.Length == 0,
            $"Catalog features without a controller/action plan gate: {string.Join(", ", missingKeys)}");
    }
}
