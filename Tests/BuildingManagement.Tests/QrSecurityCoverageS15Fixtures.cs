using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared builders for the S15 QR coverage tests: an in-memory <see cref="AppDbContext"/> factory,
/// a <see cref="QrSecurityService"/> with a fixed test secret, and helpers that reproduce the
/// capability ids, hashes and registry references the service computes internally.
/// </summary>
internal static class QrSecurityCoverageS15Fixtures
{
    internal const string SecretKey = "unit-test-qr-secret-key-0123456789";

    internal static QrSecurityService CreateService(
        IDbContextFactory<AppDbContext>? factory = null, string secret = SecretKey) =>
        new(factory!,
            new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["Qr:SecretKey"] = secret })
                .Build(),
            NullLogger<QrSecurityService>.Instance);

    internal static IDbContextFactory<AppDbContext> CreateFactory() =>
        new TestContextFactory(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N")).Options);

    internal static QuickTokenPayload Payload(
        string tokenId = "token-1",
        string buildingId = "b1",
        string aptId = "a1",
        string? expiresAt = null,
        int maxUses = 1,
        bool oneTime = true,
        string purpose = "login") => new()
    {
        BuildingId = buildingId,
        AptId = aptId,
        AptNumber = 1,
        FloorOrder = 0,
        ExpiresAt = expiresAt ?? DateTime.UtcNow.AddMinutes(5).ToString("o"),
        MaxUses = maxUses,
        OneTime = oneTime,
        TokenId = tokenId,
        Purpose = purpose
    };

    internal static QrCapabilityEntity Capability(
        QuickTokenPayload payload,
        byte targetType,
        string? targetReference = null,
        byte[]? tokenHash = null,
        string? buildingId = null,
        string? apartmentId = null,
        DateTime? expiresAtUtc = null,
        DateTime? revokedAtUtc = null,
        int maxUses = 1) => new()
    {
        CapabilityId = CapabilityIdFor(payload.TokenId, targetType),
        BuildingId = buildingId ?? payload.BuildingId,
        ApartmentId = apartmentId ?? payload.AptId,
        TargetType = targetType,
        TargetReference = targetReference ?? payload.TokenId,
        TokenHash = tokenHash ?? Sha256(payload.TokenId),
        IssuedAtUtc = DateTime.UtcNow,
        ExpiresAtUtc = expiresAtUtc ?? DateTime.UtcNow.AddMinutes(10),
        MaxUses = maxUses,
        RevokedAtUtc = revokedAtUtc
    };

    internal static QrCapabilityUseEntity Use(Guid capabilityId, string? useReference = null, byte outcome = 1) => new()
    {
        UseId = Guid.NewGuid(),
        CapabilityId = capabilityId,
        UsedAtUtc = DateTime.UtcNow,
        UseReference = useReference,
        Outcome = outcome
    };

    internal static async Task SeedAsync(IDbContextFactory<AppDbContext> factory, params object[] entities)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.AddRange(entities);
        await db.SaveChangesAsync();
    }

    internal static Guid CapabilityIdFor(string tokenId, byte targetType) =>
        new(SHA256.HashData(Encoding.UTF8.GetBytes(targetType + ":" + tokenId)).AsSpan(0, 16));

    internal static string RecoveryRegistryId(string buildingId, string apartmentId) =>
        "recovery:" + Convert.ToHexString(SHA256.HashData(
            Encoding.UTF8.GetBytes(buildingId + "|" + apartmentId))).ToLowerInvariant();

    internal static byte[] Sha256(string value) =>
        SHA256.HashData(Encoding.UTF8.GetBytes(value));

    /// <summary>Seals arbitrary JSON with the service's private AES-GCM helper to build authentic-but-odd payloads.</summary>
    internal static string SealPayload(QrSecurityService service, string json)
    {
        var method = typeof(QrSecurityService)
            .GetMethod("SealQuick", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("SealQuick was not found.");
        return "v2." + (string)method.Invoke(service, [json])!;
    }

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
