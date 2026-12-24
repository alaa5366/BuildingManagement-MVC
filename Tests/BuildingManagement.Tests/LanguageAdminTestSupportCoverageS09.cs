using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// In-memory <see cref="IDbContextFactory{TContext}"/> shared by the S09 language
/// administration coverage tests. Each instance owns an isolated database, so the
/// tests never touch the SQL Server connection used by the integration suites.
/// </summary>
internal sealed class LanguageAdminInMemoryFactoryCoverageS09 : IDbContextFactory<AppDbContext>
{
    private readonly DbContextOptions<AppDbContext> _options;

    public LanguageAdminInMemoryFactoryCoverageS09() =>
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

    public AppDbContext CreateDbContext() => new(_options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(CreateDbContext());
}
