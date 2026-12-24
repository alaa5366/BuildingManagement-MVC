using BuildingManagementMvc.Services;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the PIN entry points of <see cref="ResidentsService"/>: direct profile PIN changes and
/// the legacy apartment-wide aliases are rejected because credentials are individual.
/// </summary>
public sealed class ResidentsServicePinCoverageS10Tests
{
    [Fact]
    public async Task ChangePinAsync_IsRejected()
    {
        await using var context = new ResidentsServiceTestContext();

        var error = await Assert.ThrowsAsync<NotSupportedException>(() =>
            context.Service.ChangePinAsync(Guid.NewGuid().ToString("D"), "123456", "system"));

        Assert.Contains("enrollment", error.Message);
    }

    [Fact]
    public async Task UpdateResidentPinAsync_IsRejectedThroughTheApartmentAlias()
    {
        await using var context = new ResidentsServiceTestContext();

        await Assert.ThrowsAsync<NotSupportedException>(() =>
            context.Service.UpdateResidentPinAsync("b1", "a1", "123456"));
    }
}
