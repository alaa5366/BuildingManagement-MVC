using System.Security.Claims;
using System.Text.Encodings.Web;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>InMemory <see cref="IDbContextFactory{TContext}"/> with one isolated store per host.</summary>
public sealed class TestDbContextFactoryCoverageS07 : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;

    /// <summary>Creates a factory backed by a uniquely named InMemory database.</summary>
    public TestDbContextFactoryCoverageS07()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("S07-" + Guid.NewGuid().ToString("N"))
            // Platform services open real transactions; the InMemory provider executes them as no-ops.
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    /// <summary>When set, returned contexts throw a concurrency exception on save.</summary>
    public bool ThrowConcurrencyOnSave { get; set; }

    /// <inheritdoc />
    public AppDbContext CreateDbContext()
    {
        if (ThrowConcurrencyOnSave) return new ThrowingSaveAppDbContextCoverageS07(_options);
        return new AppDbContext(_options);
    }

    /// <inheritdoc />
    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());
}

/// <summary>Context that simulates an optimistic-concurrency failure on save.</summary>
internal sealed class ThrowingSaveAppDbContextCoverageS07(DbContextOptions<AppDbContext> options)
    : AppDbContext(options)
{
    /// <inheritdoc />
    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        => throw new DbUpdateConcurrencyException("simulated concurrency conflict");
}

/// <summary>
/// Building store fake: virtual store members return arranged aggregates while the
/// inherited InMemory-backed members keep working for list/create lookups.
/// </summary>
public sealed class FakeBuildingStoreCoverageS07 : BuildingSqlStore
{
    /// <summary>Creates the fake over an InMemory context factory.</summary>
    public FakeBuildingStoreCoverageS07(IDbContextFactory<AppDbContext> factory)
        : base(factory, NullLogger<BuildingSqlStore>.Instance)
    {
    }

    /// <summary>Aggregate returned by <see cref="GetByIdAsync"/> when no sequence is queued.</summary>
    public Building? BuildingToReturn { get; set; }
    /// <summary>Optional per-call aggregates consumed before <see cref="BuildingToReturn"/>.</summary>
    public Queue<Building?> BuildingSequence { get; } = new();
    /// <summary>Page returned by <see cref="GetSummariesPagedAsync"/>.</summary>
    public PagedResult<Building> SummariesPage { get; set; } = new();
    /// <summary>Summaries returned by <see cref="GetSummariesAsync"/>.</summary>
    public List<Building> Summaries { get; } = new();
    /// <summary>Aggregates passed to <see cref="SaveFullAsync"/>.</summary>
    public List<Building> SavedBuildings { get; } = new();
    /// <summary>Last requested page number.</summary>
    public int? LastRequestedPage { get; private set; }
    /// <summary>Last requested page size.</summary>
    public int? LastRequestedPageSize { get; private set; }
    /// <summary>Optional exception thrown by <see cref="SaveFullAsync"/> to exercise failure branches.</summary>
    public Exception? SaveException { get; set; }

    /// <inheritdoc />
    public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default)
        => Task.FromResult(BuildingSequence.Count > 0 ? BuildingSequence.Dequeue() : BuildingToReturn);

    /// <inheritdoc />
    public override Task<PagedResult<Building>> GetSummariesPagedAsync(int page, int pageSize, CancellationToken ct = default)
    {
        LastRequestedPage = page;
        LastRequestedPageSize = pageSize;
        return Task.FromResult(SummariesPage);
    }

    /// <inheritdoc />
    public override Task<List<Building>> GetSummariesAsync(CancellationToken ct = default)
        => Task.FromResult(Summaries);

    /// <inheritdoc />
    public override Task SaveFullAsync(Building building, CancellationToken ct = default)
    {
        if (SaveException is not null) throw SaveException;
        SavedBuildings.Add(building);
        return Task.CompletedTask;
    }
}

/// <summary>Authentication handler that projects X-Test-* headers into claims.</summary>
public sealed class MobileTestAuthHandlerCoverageS07(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new List<Claim>();
        void Add(string header, string claimType)
        {
            var value = Request.Headers[header].ToString();
            if (value.Length > 0) claims.Add(new Claim(claimType, value));
        }

        Add("X-Test-Role", ClaimTypes.Role);
        Add("X-Test-UserId", ClaimTypes.NameIdentifier);
        Add("X-Test-Email", ClaimTypes.Email);
        Add("X-Test-SecurityStamp", "securityStamp");
        Add("X-Test-Impersonated", "impersonated");

        var identity = new ClaimsIdentity(claims, Scheme.Name, ClaimTypes.Name, ClaimTypes.Role);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
