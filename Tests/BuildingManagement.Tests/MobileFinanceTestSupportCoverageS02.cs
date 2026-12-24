using System.Security.Claims;
using System.Text.Encodings.Web;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>One audit call captured by <see cref="RecordingAuditLoggerCoverageS02"/>.</summary>
internal sealed record AuditCallCoverageS02(
    string Action, string? BuildingId, string? UserId, string? UserRole, string Severity);

/// <summary>Records audit calls in memory so endpoint tests can assert on them without SQL Server.</summary>
internal sealed class RecordingAuditLoggerCoverageS02 : IAuditLogger
{
    public List<AuditCallCoverageS02> Calls { get; } = [];

    public Task LogAsync(
        string action,
        string? buildingId = null,
        string? apartmentId = null,
        string? userId = null,
        string? userRole = null,
        object? metadata = null,
        string severity = "info")
    {
        Calls.Add(new AuditCallCoverageS02(action, buildingId, userId, userRole, severity));
        return Task.CompletedTask;
    }

    public Task<List<AuditEntryDoc>> QueryAsync(
        string? buildingId = null, string? apartmentId = null, string? userId = null,
        DateTime? from = null, DateTime? to = null, string? action = null, string? severity = null,
        int limit = 100, string? correlationId = null) =>
        Task.FromResult(new List<AuditEntryDoc>());

    public Task<PagedResult<AuditEntryDoc>> QueryPageAsync(
        string? buildingId, string? apartmentId, string? userId, DateTime? from, DateTime? to,
        string? action, string? severity, int page, int pageSize, string? correlationId = null) =>
        Task.FromResult(new PagedResult<AuditEntryDoc>());
}

/// <summary>Creates <see cref="AppDbContext"/> instances over one shared EF InMemory database.</summary>
internal sealed class InMemoryDbContextFactoryCoverageS02(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppDbContext(options));
}

/// <summary>
/// In-memory replacement for the SQL-backed building store: returns one prepared
/// <see cref="Building"/> document and remembers saved documents.
/// </summary>
internal sealed class FakeBuildingSqlStoreCoverageS02(InMemoryDbContextFactoryCoverageS02 factory)
    : BuildingSqlStore(factory, Microsoft.Extensions.Logging.Abstractions.NullLogger<BuildingSqlStore>.Instance)
{
    public Building? Current { get; set; }
    public int SaveCount { get; private set; }

    public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default) =>
        Task.FromResult(Current is not null && string.Equals(Current.Id, id, StringComparison.Ordinal)
            ? Current
            : null);

    public override Task SaveFullAsync(Building building, CancellationToken ct = default)
    {
        Current = building;
        SaveCount++;
        return Task.CompletedTask;
    }
}

/// <summary>Holds the claims the test bearer handler projects into the request principal.</summary>
internal sealed class TestIdentityCoverageS02
{
    public List<Claim> Claims { get; } = [];
}

/// <summary>Shared request builders for the S02 mobile finance endpoint tests.</summary>
internal static class MobileFinanceRequestsCoverageS02
{
    public static readonly string[] FinanceMappings = ["MapFinanceEndpoints23"];

    public static Task<MobileFinanceTestHostCoverageS02> CreateAdminHostAsync(
        Action<AppDbContext>? seed = null) =>
        MobileFinanceTestHostCoverageS02.CreateAsync("admin", FinanceMappings, seed: seed);

    public static object CreateBody(
        string month, string categoryId, decimal amount,
        string? commandId = null, string note = "Repair", string? date = null) => new
    {
        month,
        categoryId,
        note,
        amount,
        date = date ?? DateTime.UtcNow.ToString("yyyy-MM-dd"),
        commandId = commandId ?? Guid.NewGuid().ToString("D")
    };

    public static void SeedCategory(AppDbContext db, string id, string kind) =>
        db.FinancialCategories.Add(new FinancialCategoryEntity
        {
            BuildingId = MobileFinanceTestHostCoverageS02.BuildingId,
            Id = id, Kind = kind, Name = kind + " category", IsActive = true, SortOrder = 1
        });
}

/// <summary>Accepts every request as an authenticated mobile bearer principal with fixed claims.</summary>
internal sealed class TestMobileBearerHandlerCoverageS02(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder,
    TestIdentityCoverageS02 identity)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var principal = new ClaimsPrincipal(new ClaimsIdentity(identity.Claims, "TestMobile"));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}
