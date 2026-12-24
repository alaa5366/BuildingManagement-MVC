using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared in-memory context factory for the S24 coverage tests. It can simulate a
/// database outage at context creation or a failed save for conflict-handling paths.
/// </summary>
internal sealed class TestDbContextFactoryCoverageS24(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    /// <summary>Gets or sets a value indicating whether context creation should fail.</summary>
    public bool ThrowOnCreate { get; set; }

    /// <summary>Gets or sets a value indicating whether saving changes should fail.</summary>
    public bool ThrowOnSave { get; set; }

    /// <summary>Gets or sets the exception thrown by a failing save; defaults to a <see cref="DbUpdateException"/>.</summary>
    public Exception? SaveException { get; set; }

    public AppDbContext CreateDbContext()
    {
        if (ThrowOnCreate) throw new InvalidOperationException("Simulated database failure.");
        return ThrowOnSave
            ? new ThrowingAppDbContextCoverageS24(options) { ExceptionToThrow = SaveException }
            : new AppDbContext(options);
    }

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());
}

/// <summary>Context whose save always fails, used to exercise conflict handling in services.</summary>
internal sealed class ThrowingAppDbContextCoverageS24(DbContextOptions<AppDbContext> options)
    : AppDbContext(options)
{
    /// <summary>Gets or sets the exception raised by <see cref="SaveChangesAsync(bool, CancellationToken)"/>.</summary>
    public Exception? ExceptionToThrow { get; set; }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
        => throw ExceptionToThrow ?? new DbUpdateException("Simulated database update failure.");
}

/// <summary>Creates isolated in-memory database options for the S24 coverage tests.</summary>
internal static class TestOptionsCoverageS24
{
    public static DbContextOptions<AppDbContext> Create() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("coverage-s24-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
}
