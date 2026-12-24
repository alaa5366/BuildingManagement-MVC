using System.Reflection;
using BuildingManagementMvc.Controllers;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the private login-error mapping of AccountController by
/// invoking it through reflection: every documented error code (and the null and
/// unknown fallbacks) must produce a non-empty localized message.
/// </summary>
public sealed class AccountErrorMappingCoverageS20Tests
{
    [Theory]
    [InlineData("building-not-found")]
    [InlineData("building-required")]
    [InlineData("floor-required")]
    [InlineData("floor-not-found")]
    [InlineData("apartment-required")]
    [InlineData("phone-required")]
    [InlineData("pin-required")]
    [InlineData("apartment-not-found")]
    [InlineData("no-admin")]
    [InlineData("wrong-credentials")]
    [InlineData("wrong-wa")]
    [InlineData("wrong-pin")]
    [InlineData("not-in-building")]
    [InlineData("not-superadmin")]
    [InlineData("pin-not-set")]
    [InlineData("account-disabled")]
    [InlineData("account-inactive")]
    [InlineData(null)]
    [InlineData("some-unknown-code")]
    public void MapError_ReturnsAMessageForEveryErrorCode(string? error)
    {
        var method = typeof(AccountController).GetMethod(
            "MapError", BindingFlags.NonPublic | BindingFlags.Static);
        Assert.NotNull(method);

        var message = method!.Invoke(null, new object?[] { error, null });

        Assert.False(string.IsNullOrWhiteSpace(Assert.IsType<string>(message)));
    }

    [Fact]
    public void MapError_ForADisabledAccount_AppendsTheReason()
    {
        var method = typeof(AccountController).GetMethod(
            "MapError", BindingFlags.NonPublic | BindingFlags.Static)!;

        var withoutReason = Assert.IsType<string>(
            method.Invoke(null, new object?[] { "account-disabled", null }));
        var withReason = Assert.IsType<string>(
            method.Invoke(null, new object?[] { "account-disabled", "policy" }));

        Assert.NotEqual(withoutReason, withReason);
        Assert.True(withReason.Length > withoutReason.Length);
    }
}
