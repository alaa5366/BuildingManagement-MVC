using BuildingManagement.Mobile.Contracts;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

public sealed class MobileContextOrderingTests
{
    private static MobileContextDto Context(string role, string? buildingId = null,
        string? buildingName = null, int? apartmentNumber = null) =>
        new(role, "Name", buildingId, apartmentNumber is null ? null : "apt-" + apartmentNumber,
            null, [], BuildingName: buildingName, ApartmentNumber: apartmentNumber);

    [Fact]
    public void Apartments_come_before_the_building_admin()
    {
        var ordered = MobileContextOrdering.Order(new[]
        {
            Context("admin", "b1", "برج الياسمين"),
            Context("resident", "b1", "برج الياسمين", 2),
            Context("resident", "b1", "برج الياسمين", 1)
        });

        Assert.Equal(new[] { "resident", "resident", "admin" }, ordered.Select(item => item.Role).ToArray());
        Assert.Equal(new int?[] { 1, 2, null }, ordered.Select(item => item.ApartmentNumber).ToArray());
    }

    [Fact]
    public void Contexts_are_grouped_by_building_name()
    {
        var ordered = MobileContextOrdering.Order(new[]
        {
            Context("resident", "b2", "بيت ثانٍ", 1),
            Context("admin", "b1", "برج أول"),
            Context("resident", "b1", "برج أول", 5)
        });

        Assert.Equal(new[] { "b1", "b1", "b2" }, ordered.Select(item => item.BuildingId).ToArray());
    }

    [Fact]
    public void Tenant_and_platform_workspaces_come_last()
    {
        var ordered = MobileContextOrdering.Order(new[]
        {
            Context("superadmin"),
            Context("tenantbilling"),
            Context("resident", "b1", "برج", 1)
        });

        Assert.Equal("resident", ordered[0].Role);
        Assert.Equal("tenantbilling", ordered[1].Role);
        Assert.Equal("superadmin", ordered[2].Role);
    }

    [Theory]
    [InlineData("resident", 0)]
    [InlineData("ADMIN", 1)]
    [InlineData("tenantbilling", 2)]
    [InlineData("superadmin", 3)]
    [InlineData(null, 4)]
    public void Role_rank_is_stable(string? role, int expected) =>
        Assert.Equal(expected, MobileContextOrdering.RoleRank(role));
}
