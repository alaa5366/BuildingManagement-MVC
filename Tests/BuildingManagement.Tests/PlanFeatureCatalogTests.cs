using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

public class PlanFeatureCatalogTests
{
    [Fact]
    public void EveryPlanFeatureIsKnownUniqueAndDocumented()
    {
        Assert.NotEmpty(PlanFeatureCatalog.All);
        Assert.Equal(
            PlanFeatureCatalog.All.Count,
            PlanFeatureCatalog.All.Select(definition => definition.Key).Distinct().Count());

        foreach (var definition in PlanFeatureCatalog.All)
        {
            Assert.True(PlanFeatureCatalog.IsKnown(definition.Key), "known: " + definition.Key);
            Assert.False(string.IsNullOrWhiteSpace(definition.Name), "name: " + definition.Key);
            Assert.False(string.IsNullOrWhiteSpace(definition.Description), "description: " + definition.Key);
        }

        Assert.False(PlanFeatureCatalog.IsKnown("not-a-real-feature"));
    }
}
