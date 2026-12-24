// =====================================================================
//  KeyedLock - قفل لكل مفتاح (Uid مثلاً) لمنع تعارض الكتابة المتزامنة
// =====================================================================
using System.Collections.Concurrent;

namespace BuildingManagementMvc.Data;

/// <summary>
/// Per-key asynchronous mutex. Work that uses the same key runs one at a time; different keys run in parallel.
/// Entries are ref-counted and removed once the last waiter releases, so short-lived keys do not
/// accumulate for the lifetime of the process (finding DB8).
/// </summary>
public static class KeyedLock
{
    private static readonly ConcurrentDictionary<string, LockEntry> _locks = new();

    /// <summary>
    /// Waits for the lock of a key and returns a handle that releases it when disposed.
    /// </summary>
    public static async Task<IDisposable> AcquireAsync(string key, CancellationToken ct = default)
    {
        var entry = _locks.AddOrUpdate(key,
            _ => new LockEntry { Waiters = 1 },
            (_, existing) =>
            {
                Interlocked.Increment(ref existing.Waiters);
                return existing;
            });
        try
        {
            await entry.Semaphore.WaitAsync(ct);
            return new Releaser(key, entry);
        }
        catch
        {
            ReleaseEntry(key, entry);
            throw;
        }
    }

    private static void ReleaseEntry(string key, LockEntry entry)
    {
        if (Interlocked.Decrement(ref entry.Waiters) != 0) return;
        if (_locks.TryRemove(new KeyValuePair<string, LockEntry>(key, entry)))
            entry.Semaphore.Dispose();
    }

    private sealed class LockEntry
    {
        internal SemaphoreSlim Semaphore { get; } = new(1, 1);
        internal int Waiters;
    }

    private sealed class Releaser(string key, LockEntry entry) : IDisposable
    {
        private int _disposed;

        /// <summary>
        /// Releases the lock so the next waiter for the same key can continue.
        /// </summary>
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            entry.Semaphore.Release();
            ReleaseEntry(key, entry);
        }
    }
}
