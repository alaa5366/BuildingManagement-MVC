using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;

namespace BuildingManagementMvc.Services;

/// <summary>Backup inventory and status queries.</summary>
public partial class BackupService
{

    /// <summary>
    /// Gets the known collections.
    /// </summary>
    /// <returns>A read-only dictionary mapping collection names to Arabic labels.</returns>
    public static IReadOnlyDictionary<string, string> GetKnownCollections() => KnownTables;

    /// <summary>
    /// Gets the stats.
    /// </summary>
    /// <remarks>
    /// Counts rows in every known collection. Any per-collection failure is logged as a
    /// warning and reported as a count of <c>0</c> so that one broken table does not break
    /// the whole statistics page.
    /// </remarks>
    /// <returns>A list of <see cref="BackupStats"/> ordered like <see cref="KnownTables"/>.</returns>
    public async Task<List<BackupStats>> GetStatsAsync()
    {
        var result = new List<BackupStats>();
        await using var db = await _sqlFactory.CreateDbContextAsync();
        foreach (var collection in KnownTables)
        {
            var count = 0;
            try
            {
                var entityType = BackupEntityTypes[collection.Key];
                count = await QuerySet(db, entityType).CountAsync();
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Stats count failed for target collection {Collection}", collection.Key);
            }

            result.Add(new BackupStats
            {
                Collection = collection.Key,
                LabelAr = collection.Value,
                DocCount = count,
                Selected = true
            });
        }
        return result;
    }
}
