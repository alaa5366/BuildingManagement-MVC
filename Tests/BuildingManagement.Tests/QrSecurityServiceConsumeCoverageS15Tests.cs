using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="QrSecurityService.TryConsumeQuickTokenAsync"/>: payload validation before
/// any database access, creating the capability on first use, one-time enforcement, unlimited-use
/// fallback, capability scope/hash/registry mismatches, revocation, expiry, maximum uses and device
/// fingerprint binding.
/// </summary>
public class QrSecurityServiceConsumeCoverageS15Tests
{
    [Fact]
    public async Task TryConsume_RejectsInvalidPayloadsBeforeTouchingTheDatabase()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService();
        var now = DateTime.UtcNow;

        Assert.False(await service.TryConsumeQuickTokenAsync(null!));
        Assert.False(await service.TryConsumeQuickTokenAsync(QrSecurityCoverageS15Fixtures.Payload(tokenId: " ")));
        Assert.False(await service.TryConsumeQuickTokenAsync(
            QrSecurityCoverageS15Fixtures.Payload(tokenId: new string('t', 129))));
        Assert.False(await service.TryConsumeQuickTokenAsync(QrSecurityCoverageS15Fixtures.Payload(buildingId: "")));
        Assert.False(await service.TryConsumeQuickTokenAsync(QrSecurityCoverageS15Fixtures.Payload(aptId: " ")));
        Assert.False(await service.TryConsumeQuickTokenAsync(
            QrSecurityCoverageS15Fixtures.Payload(expiresAt: "not-a-date")));
        Assert.False(await service.TryConsumeQuickTokenAsync(
            QrSecurityCoverageS15Fixtures.Payload(expiresAt: now.AddMinutes(-1).ToString("o"))));
        Assert.False(await service.TryConsumeQuickTokenAsync(
            QrSecurityCoverageS15Fixtures.Payload(), new string('d', 161)));
    }

    [Fact]
    public async Task TryConsume_RejectsRecoveryTokenThatWasNeverRegistered()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());

        Assert.False(await service.TryConsumeQuickTokenAsync(
            QrSecurityCoverageS15Fixtures.Payload(purpose: "recovery")));
    }

    [Fact]
    public async Task TryConsume_CreatesQuickCapability_AndEnforcesOneTime()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload(oneTime: true);

        Assert.True(await service.TryConsumeQuickTokenAsync(payload, "device-A"));
        Assert.False(await service.TryConsumeQuickTokenAsync(payload, "device-A"));

        await using var db = await factory.CreateDbContextAsync();
        var capability = await db.QrCapabilities.SingleAsync();
        Assert.Equal(1, capability.MaxUses);
        Assert.Equal("b1", capability.BuildingId);
        Assert.Single(await db.QrCapabilityUses.ToListAsync());
    }

    [Fact]
    public async Task TryConsume_KeepsUnlimitedUses_WhenMaxUsesIsNotPositive()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload(oneTime: false, maxUses: 0);

        Assert.True(await service.TryConsumeQuickTokenAsync(payload));
        Assert.True(await service.TryConsumeQuickTokenAsync(payload));

        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(int.MaxValue, (await db.QrCapabilities.SingleAsync()).MaxUses);
    }

    [Fact]
    public async Task TryConsume_RejectsCapabilityWithMismatchedTokenHash()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, tokenHash: QrSecurityCoverageS15Fixtures.Sha256("other")));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsCapabilityWithMismatchedBuilding()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, buildingId: "other-building"));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsCapabilityWithMismatchedApartment()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, apartmentId: "other-apartment"));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsRecoveryCapabilityWithWrongRegistryReference()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload(purpose: "recovery");
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 2, targetReference: "recovery:someone-else"));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsRevokedCapability()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, revokedAtUtc: DateTime.UtcNow));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsExpiredCapability()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory,
            QrSecurityCoverageS15Fixtures.Capability(payload, 3, expiresAtUtc: DateTime.UtcNow.AddMinutes(-1)));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_RejectsWhenMaximumUsesWasReached()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 1);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload));
    }

    [Fact]
    public async Task TryConsume_BindsToDeviceFingerprint()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 5);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId, "device-A"));

        Assert.False(await service.TryConsumeQuickTokenAsync(payload, "device-B"));
        Assert.True(await service.TryConsumeQuickTokenAsync(payload, "device-A"));
    }

    [Fact]
    public async Task TryConsume_AllowsFingerprintWhenPriorUseHasNoReference()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var payload = QrSecurityCoverageS15Fixtures.Payload();
        var capability = QrSecurityCoverageS15Fixtures.Capability(payload, 3, maxUses: 5);
        await QrSecurityCoverageS15Fixtures.SeedAsync(factory, capability,
            QrSecurityCoverageS15Fixtures.Use(capability.CapabilityId));

        Assert.True(await service.TryConsumeQuickTokenAsync(payload, "device-B"));
    }
}
