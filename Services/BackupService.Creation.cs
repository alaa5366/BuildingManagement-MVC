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

/// <summary>Backup creation and retention.</summary>
public partial class BackupService
{

    /// <summary>
    /// Creates the backup.
    /// </summary>
    /// <remarks>
    /// Serializes each selected collection to a JSON file and packs everything into a ZIP
    /// along with a <c>README.md</c>. Per-collection failures are captured in
    /// <see cref="BackupResult.Errors"/> and do not abort the whole backup.
    /// </remarks>
    /// <param name="selectedTables">The collection names to include in the backup.</param>
    /// <param name="userId">The id of the user performing the backup (recorded in the audit log).</param>
    /// <returns>
    /// A tuple containing the produced ZIP bytes and a <see cref="BackupResult"/> describing
    /// the operation (collections, document count, file size, duration and file name).
    /// </returns>
    public async Task<(byte[] Bytes, BackupResult Result)> CreateBackupAsync(
        List<string> selectedTables, string userId)
    {
        var sw = Stopwatch.StartNew();
        var result = new BackupResult();

        var requestedTables = selectedTables?
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .ToList() ?? new List<string>();
        var unknownTables = requestedTables
            .Where(name => !KnownTables.ContainsKey(name))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (unknownTables.Count > 0)
        {
            result.Errors.Add($"Unknown backup collections: {string.Join(", ", unknownTables)}");
            result.Duration = sw.Elapsed;
            return (Array.Empty<byte>(), result);
        }

        requestedTables = requestedTables.Distinct(StringComparer.Ordinal).ToList();
        if (requestedTables.Count == 0)
        {
            result.Errors.Add("At least one valid backup collection must be selected.");
            result.Duration = sw.Elapsed;
            return (Array.Empty<byte>(), result);
        }

        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
        {
            foreach (var tableName in requestedTables)
            {

                try
                {
                    // 1) قراءة صفوف الـ collection من الداتابيز
                    var docs = await ReadTableAsync(tableName);

                    // 2) تحويلها لـ JSON منسّق
                    var json = JsonSerializer.Serialize(docs, new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });

                    // 3) إضافة الملف للـ ZIP
                    AddFileToZip(zip, $"{tableName}.json", json);
                    result.Collections.Add(tableName);
                    result.TotalDocuments += docs.Count;
                }
                catch (Exception ex)
                {
                    // فشل collection واحد يتسجل وميكملش
                    result.Errors.Add($"{tableName}: {ex.Message}");
                }
            }

            // 4) إضافة ملف README يوضح محتويات الـ ZIP
            var readme = $@"# Building Management — SQL Backup
Created: {DateTime.UtcNow:O}
By: {userId}

## Contents:
{string.Join("\n", result.Collections.Select(c => $"- {c}.json ({KnownTables[c]})"))}

## Notes:
- Each JSON file contains an array of rows.
- Each row = {{ id, data }}.
";
            AddFileToZip(zip, "README.md", readme);
        }

        sw.Stop();
        result.Success = result.Errors.Count == 0 &&
            result.Collections.Count == requestedTables.Count;
        if (!result.Success && result.Errors.Count == 0)
            result.Errors.Add("The backup archive is incomplete.");
        result.TotalCollections = result.Collections.Count;
        result.FileSize = ms.Length;
        result.Duration = sw.Elapsed;
        result.FileName = $"backup-{DateTime.UtcNow:yyyy-MM-dd-HHmm}.zip";

        // تسجيل العملية في الـ audit
        await _audit.LogAsync(
            action: "backup.create",
            userId: userId,
            userRole: "superadmin",
            metadata: new
            {
                collections = result.Collections,
                totalDocs = result.TotalDocuments,
                fileSize = result.FileSize,
                success = result.Success,
                errors = result.Errors.Count
            },
            severity: "warning");

        return (ms.ToArray(), result);
    }
}
