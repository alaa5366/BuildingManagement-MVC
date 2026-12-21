namespace BuildingManagement.Tests;

/// <summary>
/// Seeds a disposable local database for the Playwright smoke tests through
/// <see cref="E2EDatabaseSeeder"/>. It does nothing unless <c>E2E_SEED_CONNECTION</c> is set.
/// </summary>
public class E2ESeedTests
{
    [Fact]
    public async Task Seed()
    {
        var connectionString = Environment.GetEnvironmentVariable("E2E_SEED_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString)) return;

        await E2EDatabaseSeeder.SeedAsync(connectionString);
    }
}
