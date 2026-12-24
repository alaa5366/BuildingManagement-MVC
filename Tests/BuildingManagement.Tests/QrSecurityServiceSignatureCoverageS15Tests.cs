using BuildingManagementMvc;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the constructor secret resolution and the HMAC signature helpers of
/// <see cref="QrSecurityService"/>: stable QR links and immutable invoice verification links,
/// including missing/placeholder secrets, invalid inputs and non-hex signatures.
/// </summary>
public class QrSecurityServiceSignatureCoverageS15Tests
{
    [Fact]
    public void Constructor_Throws_WhenSecretIsMissingOrPlaceholder()
    {
        var placeholder = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Qr:SecretKey"] = "CHANGE_ME" })
            .Build();
        var missing = new ConfigurationBuilder().Build();

        Assert.Throws<InvalidOperationException>(() =>
            new QrSecurityService(null!, placeholder, NullLogger<QrSecurityService>.Instance));
        Assert.Throws<InvalidOperationException>(() =>
            new QrSecurityService(null!, missing, NullLogger<QrSecurityService>.Instance));
    }

    [Fact]
    public void Constructor_AcceptsExcelSecretFallback()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Excel:SecretKey"] = "fallback-secret-key" })
            .Build();
        var service = new QrSecurityService(null!, config, NullLogger<QrSecurityService>.Instance);

        Assert.StartsWith("v2.", service.GenerateQuickToken(new QuickQrOptions()));
    }

    [Fact]
    public void VerifyStableQr_RejectsShortAndAlteredSignatures()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var signature = service.SignStableQr("/Account/Qr", "b=1&a=2");

        Assert.False(service.VerifyStableQr("/Account/Qr", "b=1&a=2", signature[..8]));
        var altered = signature.ToCharArray();
        altered[0] = altered[0] == '0' ? '1' : '0';
        Assert.False(service.VerifyStableQr("/Account/Qr", "b=1&a=2", new string(altered)));
        Assert.False(service.VerifyStableQr("/Account/Qr", "b=1&a=2", string.Empty));
    }

    [Fact]
    public void SignInvoiceVerification_RejectsEmptyOrOverlongInvoiceNumber()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();

        Assert.Throws<ArgumentException>(() => service.SignInvoiceVerification(""));
        Assert.Throws<ArgumentException>(() => service.SignInvoiceVerification("   "));
        Assert.Throws<ArgumentException>(() => service.SignInvoiceVerification(new string('1', 129)));
    }

    [Fact]
    public void VerifyInvoiceVerification_RejectsMalformedInputs()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var signature = service.SignInvoiceVerification("INV-1");

        Assert.False(service.VerifyInvoiceVerification("", signature));
        Assert.False(service.VerifyInvoiceVerification(new string('1', 129), signature));
        Assert.False(service.VerifyInvoiceVerification("INV-1", null));
        Assert.False(service.VerifyInvoiceVerification("INV-1", "abc"));
        Assert.False(service.VerifyInvoiceVerification("INV-1", new string('z', 64)));
        Assert.False(service.VerifyInvoiceVerification("INV-2", signature));
        Assert.True(service.VerifyInvoiceVerification("INV-1", signature));
        Assert.True(service.VerifyInvoiceVerification("INV-1", signature.ToUpperInvariant()));
    }
}
