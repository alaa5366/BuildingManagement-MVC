using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class PlanFeatureCatalogTests_ext
{
    [Fact]
    public void All_DefinitionsAreStableAndUnique()
    {
        Assert.NotEmpty(PlanFeatureCatalog.All);
        Assert.Equal(PlanFeatureCatalog.All.Count,
            PlanFeatureCatalog.All.Select(item => item.Key).Distinct(StringComparer.Ordinal).Count());
        foreach (var definition in PlanFeatureCatalog.All)
        {
            Assert.Matches("^[a-z][a-z0-9_]*$", definition.Key);
            Assert.False(string.IsNullOrWhiteSpace(definition.Name));
            Assert.False(string.IsNullOrWhiteSpace(definition.Description));
        }
    }

    [Fact]
    public void IsKnown_AcceptsOnlyCatalogKeys()
    {
        Assert.All(PlanFeatureCatalog.All, item => Assert.True(PlanFeatureCatalog.IsKnown(item.Key)));
        Assert.False(PlanFeatureCatalog.IsKnown(null));
        Assert.False(PlanFeatureCatalog.IsKnown(" "));
        Assert.False(PlanFeatureCatalog.IsKnown("not-a-feature"));
        Assert.False(PlanFeatureCatalog.IsKnown("WALLET"));
    }

    [Fact]
    public void Find_ReturnsTheMatchingDefinition()
    {
        var expected = PlanFeatureCatalog.All[0];

        var found = PlanFeatureCatalog.Find(expected.Key);

        Assert.NotNull(found);
        Assert.Equal(expected, found);
        Assert.Null(PlanFeatureCatalog.Find("not-a-feature"));
        Assert.Null(PlanFeatureCatalog.Find(null));
    }
}
