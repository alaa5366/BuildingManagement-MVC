using System.Security.Cryptography;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the recovery-QR lifecycle of <see cref="QrSecurityService"/>:
/// <see cref="QrSecurityService.RegisterRecoveryTokenAsync"/> input/scope/expiry validation, persisted
/// capability fields, replacement of a previous recovery capability, use-count derivation, and
/// <see cref="QrSecurityService.RevokeRecoveryTokenAsync"/> for present and absent capabilities.
/// </summary>
public class QrSecurityServiceRecoveryCoverageS15Tests
{
    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("v1.payload")]
    public async Task RegisterRecoveryToken_RejectsTokenWithoutV2Prefix(string token)
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterRecoveryTokenAsync(token, "b1", "a1"));
    }

    [Fact]
    public async Task RegisterRecoveryToken_RejectsTamperedToken()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());

        await Assert.ThrowsAsync<CryptographicException>(() =>
            service.RegisterRecoveryTokenAsync("v2.garbage", "b1", "a1"));
    }

    [Fact]
    public async Task RegisterRecoveryToken_RejectsOutOfScopeOrExpiredTokens()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());

        var loginToken = service.GenerateQuickToken(new QuickQrOptions { BuildingId = "b1", AptId = "a1" });
        var otherBuilding = service.GenerateQuickToken(RecoveryOptions(buildingId: "b2"));
        var otherApartment = service.GenerateQuickToken(RecoveryOptions(aptId: "a2"));
        var expired = service.GenerateQuickToken(RecoveryOptions(validity: TimeSpan.FromMinutes(-1)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterRecoveryTokenAsync(loginToken, "b1", "a1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterRecoveryTokenAsync(otherBuilding, "b1", "a1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterRecoveryTokenAsync(otherApartment, "b1", "a1"));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.RegisterRecoveryTokenAsync(expired, "b1", "a1"));
    }

    [Fact]
    public async Task RegisterRecoveryToken_PersistsCapabilityForTheRegistry()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var token = service.GenerateQuickToken(RecoveryOptions());

        await service.RegisterRecoveryTokenAsync(token, "b1", "a1");

        await using var db = await factory.CreateDbContextAsync();
        var capability = await db.QrCapabilities.SingleAsync();
        Assert.Equal(2, capability.TargetType);
        Assert.Equal(QrSecurityCoverageS15Fixtures.RecoveryRegistryId("b1", "a1"), capability.TargetReference);
        Assert.Equal("b1", capability.BuildingId);
        Assert.Equal("a1", capability.ApartmentId);
        Assert.Equal(1, capability.MaxUses);
        Assert.True(capability.ExpiresAtUtc > DateTime.UtcNow);
        Assert.NotEqual(Guid.Empty, capability.CapabilityId);
    }

    [Fact]
    public async Task RegisterRecoveryToken_ReplacementRevokesThePreviousCapability()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);

        await service.RegisterRecoveryTokenAsync(service.GenerateQuickToken(RecoveryOptions()), "b1", "a1");
        await service.RegisterRecoveryTokenAsync(service.GenerateQuickToken(RecoveryOptions()), "b1", "a1");

        await using var db = await factory.CreateDbContextAsync();
        var capabilities = await db.QrCapabilities.ToListAsync();
        Assert.Equal(2, capabilities.Count);
        var replaced = Assert.Single(capabilities, item => item.RevokedAtUtc.HasValue);
        Assert.Equal("recovery-token-replaced", replaced.RevokedByReference);
        Assert.Single(capabilities, item => item.RevokedAtUtc is null);
    }

    [Theory]
    [InlineData(5, 5)]
    [InlineData(0, 1)]
    public async Task RegisterRecoveryToken_DerivesMaxUsesFromPayload(int payloadMaxUses, int expectedMaxUses)
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var token = service.GenerateQuickToken(RecoveryOptions(oneTime: false, maxUses: payloadMaxUses));

        await service.RegisterRecoveryTokenAsync(token, "b1", "a1");

        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(expectedMaxUses, (await db.QrCapabilities.SingleAsync()).MaxUses);
    }

    [Fact]
    public async Task RegisteredRecoveryToken_CanBeValidatedAndConsumed()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        var token = service.GenerateQuickToken(RecoveryOptions());
        await service.RegisterRecoveryTokenAsync(token, "b1", "a1");

        var validation = await service.ValidateQuickToken(token);

        Assert.True(validation.IsSuccess);
        Assert.True(await service.TryConsumeQuickTokenAsync(validation.Data!));
    }

    [Fact]
    public async Task RevokeRecoveryToken_ReturnsFalse_WhenNothingIsActive()
    {
        var service = QrSecurityCoverageS15Fixtures.CreateService(QrSecurityCoverageS15Fixtures.CreateFactory());

        Assert.False(await service.RevokeRecoveryTokenAsync("b1", "a1"));
    }

    [Fact]
    public async Task RevokeRecoveryToken_MarksCapabilityRevoked()
    {
        var factory = QrSecurityCoverageS15Fixtures.CreateFactory();
        var service = QrSecurityCoverageS15Fixtures.CreateService(factory);
        await service.RegisterRecoveryTokenAsync(service.GenerateQuickToken(RecoveryOptions()), "b1", "a1");

        Assert.True(await service.RevokeRecoveryTokenAsync("b1", "a1"));
        Assert.False(await service.RevokeRecoveryTokenAsync("b1", "a1"));

        await using var db = await factory.CreateDbContextAsync();
        var capability = await db.QrCapabilities.SingleAsync();
        Assert.NotNull(capability.RevokedAtUtc);
        Assert.Equal("recovery-token-revoked", capability.RevokedByReference);
    }

    private static QuickQrOptions RecoveryOptions(
        string buildingId = "b1",
        string aptId = "a1",
        TimeSpan? validity = null,
        bool oneTime = true,
        int maxUses = 1) => new()
    {
        BuildingId = buildingId,
        AptId = aptId,
        AptNumber = 1,
        FloorOrder = 0,
        Validity = validity ?? TimeSpan.FromMinutes(5),
        MaxUses = maxUses,
        OneTime = oneTime,
        Purpose = "recovery"
    };
}
