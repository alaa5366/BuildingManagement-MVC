using BuildingManagementMvc;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the capability checks performed by <see cref="QrSecurityService.ValidateQuickToken"/>
/// once a payload decodes: matching capability, token-hash and building/apartment scope mismatches,
/// recovery registry reference, revocation, capability expiry, maximum uses (one-time and reusable)
/// and device-fingerprint binding.
/// </summary>
public class QrSecurityServiceCapabilityCoverageS15Tests
{
    [Fact]
    public async Task ValidateQuickToken_AcceptsMatchingCapability()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 5));

        var result = await service.ValidateQuickToken(token);

        Assert.True(result.IsSuccess);
        Assert.Equal(payload.TokenId, result.Data!.TokenId);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsCapabilityWithMismatchedTokenHash()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, tokenHash: QrSecurityCoverageS15Fixtures.Sha256("other")));

        Assert.False((await service.ValidateQuickToken(token)).IsSuccess);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsCapabilityWithMismatchedBuilding()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, buildingId: "other-building"));

        Assert.False((await service.ValidateQuickToken(token)).IsSuccess);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsCapabilityWithMismatchedApartment()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, apartmentId: "other-apartment"));

        Assert.False((await service.ValidateQuickToken(token)).IsSuccess);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsRevokedCapability()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, revokedAtUtc: DateTime.UtcNow));

        Assert.False((await service.ValidateQuickToken(token)).IsSuccess);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsExpiredCapability()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, expiresAtUtc: DateTime.UtcNow.AddMinutes(-1)));

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("The_QR_Has_Expired"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsOneTimeTokenThatWasAlreadyUsed()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 1);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId));

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("This_QR_Has_Already_Been_Used"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsReusableTokenThatReachedMaximumUses()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync(oneTime: false, maxUses: 2);
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 2);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId),
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId));

        var result = await service.ValidateQuickToken(token);

        Assert.False(result.IsSuccess);
        Assert.Equal(Loc.T("This_QR_Has_Reached_Its_Maximum"), result.Error);
    }

    [Fact]
    public async Task ValidateQuickToken_BindsCapabilityToDeviceFingerprint()
    {
        var (service, factory, token, payload) = await IssuedQuickTokenAsync();
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 5);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId, "device-A"));

        var mismatch = await service.ValidateQuickToken(token, "device-B");
        var match = await service.ValidateQuickToken(token, "device-A");

        Assert.False(mismatch.IsSuccess);
        Assert.Equal(Loc.T("This_QR_Is_Linked_To_Another"), mismatch.Error);
        Assert.True(match.IsSuccess);
    }

    [Fact]
    public async Task ValidateQuickToken_RejectsRecoveryCapabilityWithWrongRegistryReference()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var token = service.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = "b1", AptId = "a1", Purpose = "recovery"
        });
        await service.RegisterRecoveryTokenAsync(token, "b1", "a1");
        await using (var db = await factory.CreateDbContextAsync())
        {
            var capability = await db.QrCapabilities.SingleAsync();
            capability.TargetReference = "recovery:someone-else";
            await db.SaveChangesAsync();
        }

        Assert.False((await service.ValidateQuickToken(token)).IsSuccess);
    }

    private static async Task<(QrSecurityService Service, IDbContextFactory<AppDbContext> Factory, string Token,
        QuickTokenPayload Payload)> IssuedQuickTokenAsync(bool oneTime = true, int maxUses = 1)
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var token = service.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = "b1", AptId = "a1", OneTime = oneTime, MaxUses = maxUses
        });
        var payload = (await service.ValidateQuickToken(token)).Data!;
        return (service, factory, token, payload);
    }
}
