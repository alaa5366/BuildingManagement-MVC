using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.SqlServerIntegration;

/// <summary>Exercises the production heartbeat path against independent SQL Server DbContexts.</summary>
[Trait("Category", "SqlServerIntegration")]
[Collection(SqlServerIntegrationCollection.Name)]
public sealed class SqlServerPresenceIntegrationTests
{
    private sealed class SqlServerContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public SqlServerContextFactory(string connectionString)
        {
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString, options => options.CommandTimeout(60))
                .Options;
        }

        public AppDbContext CreateDbContext() => new(_options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    [SqlServerFact]
    public async Task SqlServer_concurrent_heartbeats_for_same_legacy_uid_keep_one_session_and_all_observations()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        Assert.False(string.IsNullOrWhiteSpace(connectionString));

        var factory = new SqlServerContextFactory(connectionString!);
        var service = new PresenceService(factory, NullLogger<PresenceService>.Instance);
        var uid = "qa-presence-" + Guid.NewGuid().ToString("N");
        const string buildingId = "qa-presence-concurrency";
        const int concurrentHeartbeats = 32;

        try
        {
            // Each invocation obtains its own DbContext and SQL connection from the factory.
            await Task.WhenAll(Enumerable.Range(0, concurrentHeartbeats).Select(_ =>
                service.HeartbeatAsync(uid, string.Empty, buildingId)));

            await using var verify = await factory.CreateDbContextAsync();
            var activeSessions = await verify.PresenceSessions
                .AsNoTracking()
                .Where(session => session.LegacyUid == uid && session.Status == 0)
                .ToListAsync();

            var session = Assert.Single(activeSessions);
            Assert.Equal(buildingId, session.BuildingId);

            var heartbeatCount = await verify.PresenceHeartbeats
                .AsNoTracking()
                .CountAsync(heartbeat => heartbeat.PresenceSessionId == session.PresenceSessionId);

            Assert.Equal(concurrentHeartbeats, heartbeatCount);
            Assert.True(session.ExpiresAtUtc > DateTime.UtcNow);
        }
        finally
        {
            await using var cleanup = await factory.CreateDbContextAsync();
            var sessionIds = await cleanup.PresenceSessions
                .Where(session => session.LegacyUid == uid)
                .Select(session => session.PresenceSessionId)
                .ToListAsync();
            var heartbeats = await cleanup.PresenceHeartbeats
                .Where(heartbeat => sessionIds.Contains(heartbeat.PresenceSessionId))
                .ToListAsync();
            cleanup.PresenceHeartbeats.RemoveRange(heartbeats);
            var sessions = await cleanup.PresenceSessions
                .Where(session => sessionIds.Contains(session.PresenceSessionId))
                .ToListAsync();
            cleanup.PresenceSessions.RemoveRange(sessions);
            await cleanup.SaveChangesAsync();
        }
    }
}
