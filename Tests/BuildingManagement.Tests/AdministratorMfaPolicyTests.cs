using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class AdministratorMfaPolicyTests
{
    [Theory]
    [InlineData("superadmin")]
    [InlineData("tenantbilling")]
    [InlineData("admin")]
    [InlineData("building-admin")]
    public void Administrator_roles_do_not_require_mandatory_mfa_enrollment(string role)
    {
        Assert.False(AdministratorMfaPolicy.RequiresMfa(role));
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("building-admin")]
    [InlineData("resident")]
    [InlineData("building-visitor")]
    [InlineData(null)]
    public void Non_administrator_roles_do_not_require_mfa(string? role)
    {
        Assert.False(AdministratorMfaPolicy.RequiresMfa(role));
    }
}
