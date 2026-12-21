using BuildingManagementMvc.Startup;

namespace BuildingManagement.Tests;

public class ObservabilitySetupTests
{
    [Fact]
    public void ResolveEndpoint_ReturnsUri_ForAbsoluteAddress()
    {
        var endpoint = ObservabilitySetup.ResolveEndpoint("http://localhost:4317");

        Assert.NotNull(endpoint);
        Assert.Equal("localhost", endpoint!.Host);
        Assert.Equal(4317, endpoint.Port);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-url")]
    [InlineData("/relative/path")]
    public void ResolveEndpoint_ReturnsNull_ForMissingOrInvalidValue(string? value)
    {
        Assert.Null(ObservabilitySetup.ResolveEndpoint(value));
    }
}
