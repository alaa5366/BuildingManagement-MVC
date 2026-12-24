using System.Reflection;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the shared mobile helper validators in MobileApiRegistration.Helpers.cs:
/// the admin PIN shape (4-12 digits) and the optional wallet month (null or exact yyyy-MM).
/// </summary>
public sealed class MobileCoreHelpersCoverageS05Tests
{
    private static readonly MethodInfo ValidPinMethod = typeof(MobileApiRegistration).GetMethod(
        "ValidMobileAdminPin", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("ValidMobileAdminPin was not found.");

    private static readonly MethodInfo ValidMonthMethod = typeof(MobileApiRegistration).GetMethod(
        "ValidWalletMonth", BindingFlags.NonPublic | BindingFlags.Static)
        ?? throw new InvalidOperationException("ValidWalletMonth was not found.");

    private static bool ValidPin(string? pin) => (bool)ValidPinMethod.Invoke(null, [pin])!;

    private static bool ValidMonth(string? month) => (bool)ValidMonthMethod.Invoke(null, [month])!;

    [Theory]
    [InlineData("1234")]
    [InlineData("0000")]
    [InlineData("123456789012")]
    public void AdminPin_AcceptsFourToTwelveAsciiDigits(string pin) => Assert.True(ValidPin(pin));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("123")]
    [InlineData("1234567890123")]
    [InlineData("12a4")]
    [InlineData("12 34")]
    public void AdminPin_RejectsBlankWrongLengthOrNonDigits(string? pin) => Assert.False(ValidPin(pin));

    [Fact]
    public void AdminPin_UsesUnicodeDigitClassification()
    {
        // char.IsDigit accepts any Unicode decimal digit, so Arabic-Indic digits are allowed.
        Assert.True(ValidPin("١٢٣٤"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("2026-12")]
    [InlineData("2026-01")]
    public void WalletMonth_AcceptsNullOrExactYearMonth(string? month) => Assert.True(ValidMonth(month));

    [Theory]
    [InlineData("")]
    [InlineData("2026-1")]
    [InlineData("2026-13")]
    [InlineData("2026-00")]
    [InlineData("abcd-ef")]
    [InlineData("2026/12")]
    public void WalletMonth_RejectsMalformedOrImpossibleMonths(string? month) => Assert.False(ValidMonth(month));
}
