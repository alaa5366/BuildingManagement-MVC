using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>Creates a fresh in-memory application context per call, like the production factory.</summary>
internal sealed class TestDbContextFactoryCoverageS04(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}

/// <summary>Building aggregate store served entirely from memory, with a controllable save failure.</summary>
internal sealed class FakeBuildingSqlStoreCoverageS04 : BuildingSqlStore
{
    public FakeBuildingSqlStoreCoverageS04() : base(null!, NullLogger<BuildingSqlStore>.Instance) { }

    internal Building? Building { get; set; }

    internal Exception? SaveException { get; set; }

    internal int SaveCount { get; private set; }

    public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default) =>
        Task.FromResult(Building is not null && Building.Id == id ? Building : null);

    public override Task SaveFullAsync(Building building, CancellationToken ct = default)
    {
        if (SaveException is not null) throw SaveException;
        SaveCount++;
        Building = building;
        return Task.CompletedTask;
    }
}

/// <summary>Audit logger that records every entry for assertions instead of writing to storage.</summary>
internal sealed class RecordingAuditLoggerCoverageS04 : IAuditLogger
{
    internal List<(string Action, string? BuildingId, string? ApartmentId, string? UserId, string? UserRole,
        object? Metadata, string Severity)> Entries { get; } = [];

    public Task LogAsync(string action, string? buildingId = null, string? apartmentId = null,
        string? userId = null, string? userRole = null, object? metadata = null, string severity = "info")
    {
        Entries.Add((action, buildingId, apartmentId, userId, userRole, metadata, severity));
        return Task.CompletedTask;
    }

    public Task<List<AuditEntryDoc>> QueryAsync(string? buildingId = null, string? apartmentId = null,
        string? userId = null, DateTime? from = null, DateTime? to = null, string? action = null,
        string? severity = null, int limit = 100, string? correlationId = null) =>
        Task.FromResult(new List<AuditEntryDoc>());

    public Task<PagedResult<AuditEntryDoc>> QueryPageAsync(string? buildingId, string? apartmentId,
        string? userId, DateTime? from, DateTime? to, string? action, string? severity, int page,
        int pageSize, string? correlationId = null) =>
        Task.FromResult(new PagedResult<AuditEntryDoc>());
}

/// <summary>Marks a synthesized request as carrying a body for minimal-API JSON binding.</summary>
internal sealed class MobileCoverageBodyDetectionFeatureCoverageS04
    : Microsoft.AspNetCore.Http.Features.IHttpRequestBodyDetectionFeature
{
    public bool CanHaveBody => true;
}
