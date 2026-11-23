using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class PlanFeatureCatalogTests
{
    [Fact]
    public void Catalog_contains_all_expected_tenant_modules_without_platform_backup()
    {
        Assert.Equal(17, PlanFeatureCatalog.All.Count);
        Assert.True(PlanFeatureCatalog.IsKnown("building_settings"));
        Assert.True(PlanFeatureCatalog.IsKnown("dvr_cctv"));
        Assert.False(PlanFeatureCatalog.IsKnown("backup"));
        Assert.Equal(PlanFeatureCatalog.All.Count,
            PlanFeatureCatalog.All.Select(feature => feature.Key).Distinct(StringComparer.Ordinal).Count());
    }
}
