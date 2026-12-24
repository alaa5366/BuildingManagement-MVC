using BuildingManagementMvc;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the payload-decoding phase of <see cref="QrSecurityService.ValidateQuickToken"/>:
/// missing/legacy prefixes, invalid base64, payloads shorter than nonce+tag, tokens sealed with a
/// different key, authentic-but-corrupt payloads (bad expiry, JSON null) and overlong device
/// fingerprints, plus tokens whose capability does not exist yet.
/// </summary>
public class QrSecurityServiceTokenValidationCoverageS15Tests
{
    [Theory]
    [InlineData("")]
    [InlineData("v1.payload")]
    [InlineData("plain-text")]
    [InlineData("v3.payload")]
    public async Task ValidateQuickToken_RejectsMissingOrUnknownPrefix(string token)
    {
        var result = await QrSecurityCoverageS15Fixtures.CreateService().ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Invalid_Token"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsNonBase64Payload()
    {
        var result = await QrSecurityCoverageS15Fixtures.CreateService()
            .ValidateQuickToken("v2.%%%not-base64%%%");

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Corrupted_Token"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsPayloadShorterThanNonceAndTag()
    {
        var token = "v2." + Convert.ToBase64String(new byte[10]);

        var result = await QrSecurityCoverageS15Fixtures.CreateService().ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("The_Token_Has_Been_Tampered_With"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsTokenEncryptedWithAnotherKey()
    {
        var token = QrSecurityCoverageS15Fixtures.CreateService()
            .GenerateQuickToken(new QuickQrOptions { BuildingId = "b1", AptId = "a1" });
        var otherKeyService = QrSecurityCoverageS15Fixtures.CreateService(secret: "another-secret-key");

        var result = await otherKeyService.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("The_Token_Has_Been_Tampered_With"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsAuthenticPayloadWithUnparsableExpiry()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var token = QrSecurityCoverageS15Fixtures.SealPayload(service,
            """{"BuildingId":"b1","AptId":"a1","ExpiresAt":"not-a-date","TokenId":"t1","Purpose":"login"}""");

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Corrupted_Token"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsAuthenticNullPayload()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var token = QrSecurityCoverageS15Fixtures.SealPayload(service, "null");

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Corrupted_Token"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsExpiredToken()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var token = service.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = "b1", AptId = "a1", Validity = TimeSpan.FromMinutes(-1)
        });

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("The_QR_Has_Expired"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsOverlongDeviceFingerprint()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var token = service.GenerateQuickToken(new QuickQrOptions { BuildingId = "b1", AptId = "a1" });

        var result = await service.ValidateQuickToken(token, new string('d', 161));

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Invalid_Token"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_AcceptsQuickTokenWithoutCapability()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());
        var token = service.GenerateQuickToken(new QuickQrOptions { BuildingId = "b1", AptId = "a1" });

        var result = await service.ValidateQuickToken(token);

        Assert.True(result.IsSuccess);
        Assert.Equal("b1", result.Data!.BuildingId);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsUnregisteredRecoveryToken()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());
        var token = service.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = "b1", AptId = "a1", Purpose = "recovery"
        });

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("Invalid_Token"), result.Error);
    }
}
