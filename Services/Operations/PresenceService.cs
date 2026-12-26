using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Data.SqlClient;
using System.Diagnostics;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Tracks online users using durable presence sessions and append-only heartbeat observations.
/// </summary>
public class PresenceService
{
    private readonly IDbContextFactory<AppDbContext> _sqlFactory;
    private readonly ILogger<PresenceService> _logger;

    public static readonly TimeSpan OnlineThreshold = TimeSpan.FromMinutes(2);

    public PresenceService(IDbContextFactory<AppDbContext> sqlFactory, ILogger<PresenceService> logger)
    {
        _sqlFactory = sqlFactory;
        _logger = logger;
    }

    /// <summary>Builds a stable document identifier for a presence record.</summary>
    public static string BuildDocId(string uid, string aptId, string buildingId) =>
        !string.IsNullOrEmpty(buildingId) && !string.IsNullOrEmpty(aptId)
            ? $"{buildingId}_{aptId}"
            : uid;

    /// <summary>Records a heartbeat without deleting historical session evidence.</summary>
    public async Task HeartbeatAsync(
        string uid,
        string aptId,
        string buildingId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(uid)) return;

        var docId = BuildDocId(uid, aptId, buildingId);
        // Same-identity heartbeats are serialized by the transaction-owned application lock above.
        // Retain deadlock retries for conflicts with other database operations.
        const int maxDeadlockRetries = 10;
        var totalTimer = Stopwatch.StartNew();

        for (var attempt = 0; ; attempt++)
        {
            var stage = "ContextCreate";
            try
            {
                var now = DateTime.UtcNow;
                await using var db = await _sqlFactory.CreateDbContextAsync(cancellationToken);
                await using var tx = await db.Database.BeginTransactionAsync(
                    System.Data.IsolationLevel.ReadCommitted, cancellationToken);

                if (db.Database.IsSqlServer())
                {
                    // Serialize heartbeats for the same legacy identity across all app instances.
                    // Transaction-owned application locks avoid hot-key range-lock deadlocks while
                    // preserving concurrency between different residents/buildings.
                    var lockResource = $"PresenceHeartbeat:{docId}";
                    await db.Database.ExecuteSqlInterpolatedAsync(
                        $@"DECLARE @lockResult int;
                          EXEC @lockResult = sys.sp_getapplock
                              @Resource = {lockResource},
                              @LockMode = 'Exclusive',
                              @LockOwner = 'Transaction',
                              @LockTimeout = 30000;
                          IF @lockResult < 0
                              THROW 51016, 'Could not acquire the presence heartbeat lock.', 1;",
                        cancellationToken);
                }

                stage = "FindSession";
                IQueryable<PresenceSessionEntity> sessionQuery;
                if (db.Database.IsSqlServer())
                {
                    // Lock only this LegacyUid active key range. HOLDLOCK protects the
                    // no-row case; UPDLOCK prevents shared-to-exclusive lock conversion.
                    sessionQuery = db.PresenceSessions.FromSqlInterpolated($"""
                        SELECT * FROM dbo.PresenceSessions WITH (UPDLOCK, HOLDLOCK, ROWLOCK)
                        WHERE LegacyUid = {docId} AND Status = 0
                        """);
                }
                else
                {
                    // InMemory provider is used by unit tests and does not support SQL lock hints.
                    sessionQuery = db.PresenceSessions.Where(x => x.LegacyUid == docId && x.Status == 0);
                }

                var session = await sessionQuery
                    .Where(x => x.LegacyUid == docId && x.Status == 0)
                    .OrderByDescending(x => x.LastSeenAtUtc)
                    .FirstOrDefaultAsync(cancellationToken);

                if (session == null)
                {
                    session = new PresenceSessionEntity
                    {
                        PresenceSessionId = Guid.NewGuid(),
                        LegacyUid = docId,
                        BuildingId = string.IsNullOrWhiteSpace(buildingId) ? null : buildingId,
                        ApartmentId = string.IsNullOrWhiteSpace(aptId) ? null : aptId,
                        StartedAtUtc = now,
                        LastSeenAtUtc = now,
                        ExpiresAtUtc = now.Add(OnlineThreshold),
                        Status = 0
                    };
                    db.PresenceSessions.Add(session);
                }
                else
                {
                    session.LastSeenAtUtc = now;
                    session.ExpiresAtUtc = now.Add(OnlineThreshold);
                    session.BuildingId = string.IsNullOrWhiteSpace(buildingId) ? session.BuildingId : buildingId;
                    session.ApartmentId = string.IsNullOrWhiteSpace(aptId) ? session.ApartmentId : aptId;
                }

                db.PresenceHeartbeats.Add(new PresenceHeartbeatEntity
                {
                    PresenceSessionId = session.PresenceSessionId,
                    ObservedAtUtc = now,
                    Signal = 0
                });

                stage = "SaveAndCommit";
                await db.SaveChangesAsync(cancellationToken);
                await tx.CommitAsync(cancellationToken);

                totalTimer.Stop();
                if (totalTimer.ElapsedMilliseconds >= 100)
                {
                    _logger.LogWarning(
                        "[Presence PERF] Heartbeat service slow: Total={TotalMs}ms Attempts={Attempts}",
                        totalTimer.ElapsedMilliseconds,
                        attempt + 1);
                }
                return;
            }
            catch (Exception ex) when (IsSqlDeadlock(ex) && attempt < maxDeadlockRetries)
            {
                var backoffMs = Math.Min(500, 20 * (1 << Math.Min(attempt, 5)));
                var delay = TimeSpan.FromMilliseconds(backoffMs + Random.Shared.Next(0, 40));
                _logger.LogDebug(
                    ex,
                    "[Presence] SQL deadlock victim; retrying heartbeat {Attempt}/{MaxAttempts} after {DelayMs}ms",
                    attempt + 1,
                    maxDeadlockRetries,
                    delay.TotalMilliseconds);
                await Task.Delay(delay, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                totalTimer.Stop();
                _logger.LogWarning(
                    ex,
                    "[Presence] Heartbeat failed at {Stage}; Total={TotalMs}ms Attempts={Attempts}",
                    stage,
                    totalTimer.ElapsedMilliseconds,
                    attempt + 1);
                return;
            }
        }
    }

    private static bool IsSqlDeadlock(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is SqlException sqlException && sqlException.Number == 1205)
                return true;
        }

        return false;
    }

    /// <summary>Gets the number of users currently online in the requested scope.</summary>
    public async Task<int> GetOnlineCountAsync(string buildingId)
    {
        try
        {
            var cutoff = DateTime.UtcNow.Subtract(OnlineThreshold);
            await using var db = await _sqlFactory.CreateDbContextAsync();
            return await db.PresenceSessions
                .Where(x => x.BuildingId == buildingId && x.Status == 0 &&
                    x.EndedAtUtc == null && x.LastSeenAtUtc >= cutoff)
                .Select(x => x.ApartmentId ?? x.LegacyUid)
                .Distinct()
                .CountAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Presence] GetOnlineCount failed");
            return 0;
        }
    }

    /// <summary>Gets recent presence records for the specified building.</summary>
    public async Task<Dictionary<string, Presence>> GetByBuildingAsync(string buildingId)
    {
        var result = new Dictionary<string, Presence>();
        try
        {
            var cutoff = DateTime.UtcNow.Subtract(OnlineThreshold);
            await using var db = await _sqlFactory.CreateDbContextAsync();
            var list = await db.PresenceSessions.AsNoTracking()
                .Where(x => x.BuildingId == buildingId && x.ApartmentId != null &&
                    x.EndedAtUtc == null && x.Status == 0)
                .GroupBy(x => x.ApartmentId!)
                .Select(g => g.OrderByDescending(x => x.LastSeenAtUtc).First())
                .ToListAsync();

            foreach (var session in list)
            {
                var aptId = session.ApartmentId!;
                result[aptId] = new Presence
                {
                    Uid = session.LegacyUid ?? session.PresenceSessionId.ToString("N"),
                    AptId = aptId,
                    BuildingId = session.BuildingId ?? "",
                    LastSeen = session.LastSeenAtUtc.ToString("o"),
                    Ts = new DateTimeOffset(session.LastSeenAtUtc, TimeSpan.Zero).ToUnixTimeMilliseconds()
                };
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Presence] GetByBuilding failed");
        }
        return result;
    }

    /// <summary>Determines whether the supplied presence timestamp represents an online user.</summary>
    public static bool IsOnline(Presence? p)
    {
        if (p == null || p.Ts <= 0) return false;
        var lastSeen = DateTimeOffset.FromUnixTimeMilliseconds(p.Ts).UtcDateTime;
        return DateTime.UtcNow - lastSeen <= OnlineThreshold;
    }

    /// <summary>Determines whether a presence timestamp falls within the recent activity window.</summary>
    public static bool IsRecent(Presence? p)
    {
        if (p == null || p.Ts <= 0) return false;
        var lastSeen = DateTimeOffset.FromUnixTimeMilliseconds(p.Ts).UtcDateTime;
        return DateTime.UtcNow - lastSeen < TimeSpan.FromHours(24);
    }

    /// <summary>Formats a presence timestamp as a human-readable elapsed-time label.</summary>
    public static string TimeAgo(Presence? p)
    {
        if (p == null || p.Ts <= 0) return Loc.T("Never_Logged_In");
        var lastSeen = DateTimeOffset.FromUnixTimeMilliseconds(p.Ts).UtcDateTime;
        var diff = DateTime.UtcNow - lastSeen;
        if (diff.TotalMinutes < 1) return Loc.T("Now");
        if (diff.TotalMinutes < 60) return Loc.T("N_Minutes_Ago", (int)diff.TotalMinutes);
        if (diff.TotalHours < 24) return Loc.T("N_Hours_Ago", (int)diff.TotalHours);
        if (diff.TotalDays < 7) return Loc.T("N_Days_Ago", (int)diff.TotalDays);
        return lastSeen.ToString("yyyy-MM-dd");
    }

    /// <summary>Closes stale sessions while retaining their heartbeat history.</summary>
    public async Task<int> ClearOldAsync(int olderThanDays = 30)
    {
        if (olderThanDays < 1) throw new ArgumentOutOfRangeException(nameof(olderThanDays));
        try
        {
            var cutoff = DateTime.UtcNow.AddDays(-olderThanDays);
            await using var db = await _sqlFactory.CreateDbContextAsync();
            return await db.PresenceSessions
                .Where(x => x.Status == 0 && x.LastSeenAtUtc < cutoff)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, (byte)1)
                    .SetProperty(x => x.EndedAtUtc, x => x.LastSeenAtUtc));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "[Presence] ClearOld failed");
            return 0;
        }
    }
}
