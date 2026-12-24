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

/// <summary>Restore preview and execution.</summary>
public partial class BackupService
{

    /// <summary>
    /// Restores the operation on the backup.
    /// </summary>
    /// <remarks>
    /// Tables are restored in a fixed order (<c>restoreOrder</c>) so that parent rows are
    /// inserted before their children. When the provider is relational, all work happens
    /// inside a single transaction that is committed on success and rolled back on failure.
    /// For non-relational test providers, changes are saved only after the full archive has
    /// validated successfully. The temporary ZIP file is always deleted at the end.
    /// </remarks>
    /// <param name="restoreSessionId"></param>
    /// <param name="selectedTables">The collection names to restore.</param>
    /// <param name="overwrite">When <c>true</c>, existing rows are updated in place; otherwise they are skipped.</param>
    /// <param name="userId">The id of the user performing the restore (recorded in the audit log).</param>
    /// <returns>A <see cref="RestoreResult"/> summarizing restored/skipped counts and any errors.</returns>
    public async Task<RestoreResult> RestoreSessionAsync(
        string restoreSessionId, List<string> selectedTables, bool overwrite, string userId)
    {
        RestoreSession? consumedSession = null;
        var nowUtc = DateTime.UtcNow;
        lock (RestoreSessionsLock)
        {
            CleanupExpiredRestoreSessionsUnderLock(nowUtc);
            if (string.IsNullOrWhiteSpace(restoreSessionId) ||
                !RestoreSessions.TryGetValue(restoreSessionId, out var session) ||
                !string.Equals(session.UserId, userId, StringComparison.Ordinal) ||
                session.ExpiresAtUtc <= nowUtc ||
                !RestoreSessions.TryRemove(restoreSessionId, out consumedSession))
            {
                consumedSession = null;
            }
        }

        if (consumedSession == null)
            return new RestoreResult { Success = false, Errors = { Loc.T("The_Temporary_File_Does_Not_Exist") } };

        return await RestoreAsyncCore(
            consumedSession.Path, selectedTables, overwrite, userId, consumedSession.Sha256);
    }
    /// <summary>
    /// يستعيد نسخة احتياطية إلى قاعدة البيانات.
    /// </summary>
    /// <param name="tempFilePath">مسار ملف النسخة الاحتياطية.</param>
    /// <param name="selectedTables">معرّف جلسة الاستعادة.</param>
    /// <param name="overwrite"></param>
    /// <param name="userId"></param>
    /// <returns>مهمة تُكمل عند انتهاء الاستعادة.</returns>
    public Task<RestoreResult> RestoreAsync(
        string tempFilePath, List<string> selectedTables, bool overwrite, string userId) =>
        RestoreAsyncCore(tempFilePath, selectedTables, overwrite, userId, expectedSha256: null);

    /// <summary> Gets or previews data through PreviewRestoreAsync. </summary>
    public async Task<RestorePreview> PreviewRestoreAsync(Stream input, string fileName, string userId)
    {
        var preview = new RestorePreview { FileName = Path.GetFileName(fileName ?? "") };
        string? tempFilePath = null;
        try
        {
            if (input is null || string.IsNullOrWhiteSpace(fileName) ||
                !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                preview.Errors.Add("A valid ZIP backup file is required.");
                return preview;
            }

            using var upload = new MemoryStream();
            await input.CopyToAsync(upload);
            var uploadedBytes = upload.ToArray();
            preview.FileSize = uploadedBytes.LongLength;
            if (uploadedBytes.LongLength == 0 || uploadedBytes.LongLength > MaxArchiveBytes)
            {
                preview.Errors.Add("Backup archive size is invalid.");
                return preview;
            }

            var zipBytes = BackupFileProtector.Unprotect(uploadedBytes);
            if (zipBytes.LongLength == 0 || zipBytes.LongLength > MaxArchiveBytes)
            {
                preview.Errors.Add("Backup archive size is invalid.");
                return preview;
            }

            using (var archiveStream = new MemoryStream(zipBytes, writable: false))
            using (var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: false))
            {
                // Apply the same strict ZIP, path, size, collection, and row-envelope
                // validation during preview that is repeated immediately before restore.
                preview.Collections.AddRange(await BackupArchiveValidator.ValidateAsync(archive));
            }

            if (preview.Collections.Count == 0 && preview.Errors.Count == 0)
                preview.Errors.Add("The ZIP does not contain any recognized backup collections.");
            if (preview.Errors.Count > 0) return preview;

            tempFilePath = Path.Combine(Path.GetTempPath(), $"restore-{Guid.NewGuid():N}.zip");
            await File.WriteAllBytesAsync(tempFilePath, zipBytes);
            var sessionId = Guid.NewGuid().ToString("N");
            var session = new RestoreSession(tempFilePath, userId,
                DateTime.UtcNow.Add(RestoreSessionLifetime),
                Convert.ToHexString(SHA256.HashData(zipBytes)));
            lock (RestoreSessionsLock)
            {
                CleanupExpiredRestoreSessionsUnderLock(DateTime.UtcNow);
                var userSessions = RestoreSessions.Values.Count(item =>
                    string.Equals(item.UserId, userId, StringComparison.Ordinal));
                if (RestoreSessions.Count >= MaxActiveRestoreSessions ||
                    userSessions >= MaxActiveRestoreSessionsPerUser)
                    throw new InvalidOperationException("Too many active restore sessions.");
                RestoreSessions[sessionId] = session;
            }

            preview.RestoreSessionId = sessionId;
            preview.TempFilePath = tempFilePath;
            preview.Success = true;
            return preview;
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Backup preview failed for {FileName}", Path.GetFileName(fileName ?? ""));
            preview.Errors.Add("The backup file could not be validated.");
            if (tempFilePath is not null)
            {
                // Best-effort cleanup of the temporary upload; never mask the original preview error.
                try { File.Delete(tempFilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
            return preview;
        }
    }

    private static void CleanupExpiredRestoreSessionsUnderLock(DateTime nowUtc)
    {
        foreach (var pair in RestoreSessions.Where(pair => pair.Value.ExpiresAtUtc <= nowUtc).ToList())
        {
            if (!RestoreSessions.TryRemove(pair.Key, out var expired)) continue;
            // Best-effort cleanup of an expired preview archive; failure is logged by the next restore.
            try { if (File.Exists(expired.Path)) File.Delete(expired.Path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    private async Task<RestoreResult> RestoreAsyncCore(
        string tempFilePath, List<string> selectedTables, bool overwrite, string userId, string? expectedSha256)
    {
        var sw = Stopwatch.StartNew();
        var result = new RestoreResult();

        // 0) الملف لازم يكون اللي اتعمل في خطوة المعاينة (restore-<guid>.zip في فولدر الـ temp)،
        //    مش أي مسار جاي من الفورم — وإلا ممكن نفتح/نمسح أي ملف على السيرفر
        if (!IsSafeRestoreFile(tempFilePath))
        {
            result.Errors.Add(Loc.T("The_Temporary_File_Does_Not_Exist"));
            return result;
        }

        // 1) تحقق إن الملف المؤقت موجود
        if (!File.Exists(tempFilePath))
        {
            result.Errors.Add(Loc.T("The_Temporary_File_Does_Not_Exist"));
            return result;
        }

        // 2) ترتيب الاستعادة حسب الـ FK (الأب قبل الابن)
        var restoreOrder = new[]
        {
            "buildings",
            "buildingSettings",
            "floors",
            "apartments",
            "financialCategories",
            "persons",
            "roleDefinitions",
            "rolePermissions",
            "userAccounts",
            "userCredentials",
            "userTwoFactorSettings",
            "userRecoveryCodes",
            "userRoleAssignments",
            "apartmentOwnerships",
            "apartmentOccupancies",
            "apartmentAccessGrants",
            "accountPermissionOverrides",
            "legacyIdentityMaps",
            "personPhoneChangeRequests",
            "financialPeriods",
            "paymentDeposits",
            "ledgerTransactions",
            "ledgerEntries",
            "financialSourceLinks",
            "financialAllocationBatches",
            "financialAllocationLines",
            "financialReconciliationRuns",
            "financialReconciliationDifferences",
            "invoiceIssues",
            "pollDefinitions",
            "pollChoiceOptions",
            "pollVotingPolicies",
            "pollEligibility",
            "pollBallots",
            "pollLifecycleEvents",
            "maintenanceRequests",
            "maintenanceAssignments",
            "maintenanceComments",
            "maintenanceAttachments",
            "maintenanceStatusEvents",
            "maintenanceLedgerLinks",
            "notificationMessages",
            "notificationRecipients",
            "notificationDeliveries",
            "notificationReadStates",
            "notificationPreferences",
            "presenceSessions",
            "presenceHeartbeats",
            "qrCapabilities",
            "qrCapabilityUses",
            "mediaDevices",
            "mediaCredentialReferences",
            "mediaProvisioningOperations",
            "mediaDeviceChannels",
            "mediaAccessSessions",
            "backupArtifacts",
            "backupJobs",
            "backupRetentionEvents",
            "restoreOperations",
            "backupScheduleConfigurations",
            "globalApplicationSettings",
            "protectedIntegrationSecrets",
            "auditEvents",
            "savedWhatsAppTemplates",
            "languages",
            "translationEntries",
            "translationValues"
        };

        // نحتفظ فقط بالجداول اللي المستخدم اختارها
        var orderedTables = restoreOrder
            .Where(t => selectedTables.Contains(t, StringComparer.Ordinal))
            .ToList();
        if (orderedTables.Count == 0 || selectedTables.Any(t => !restoreOrder.Contains(t, StringComparer.Ordinal)))
        {
            result.Errors.Add("Invalid restore collection selection.");
            // Best-effort cleanup of the temporary archive during restore.
            try { File.Delete(tempFilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return result;
        }

        try
        {
            // Keep one read handle from digest verification through ZIP processing to avoid
            // a preview/restore time-of-check-to-time-of-use replacement window.
            await using var archiveStream = new FileStream(
                tempFilePath, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (expectedSha256 != null)
            {
                var expectedHash = Convert.FromHexString(expectedSha256);
                var actualHash = await SHA256.HashDataAsync(archiveStream);
                if (!CryptographicOperations.FixedTimeEquals(expectedHash, actualHash))
                    throw new InvalidDataException("The reviewed restore archive has changed.");
                archiveStream.Position = 0;
            }

            using var zip = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);
            _ = await BackupArchiveValidator.ValidateAsync(zip);

            await using var db = await _sqlFactory.CreateDbContextAsync();

            // ✅ دعم InMemory (الـ tests) و SQL Server (الإنتاج)
            IDbContextTransaction? tx = null;
            if (db.Database.IsRelational())
            {
                tx = await db.Database.BeginTransactionAsync();
            }

            try
            {
                foreach (var tableName in orderedTables)
                {
                    var entry = zip.GetEntry($"{tableName}.json");
                    if (entry == null)
                    {
                        result.Errors.Add($"Table '{tableName}' not found in ZIP");
                        continue;
                    }

                    result.TotalCollections++;

                    using var stream = entry.Open();
                    using var reader = new StreamReader(stream);
                    var json = await reader.ReadToEndAsync();

                    try
                    {
                        var docs = JsonSerializer.Deserialize<List<Dictionary<string, JsonElement>>>(json);
                        if (docs == null) continue;

                        result.TotalDocuments += docs.Count;

                        int restored = 0;
                        int skipped = 0;

                        foreach (var doc in docs)
                        {
                            var id = doc["id"].GetString();
                            var data = doc["data"];

                            if (string.IsNullOrEmpty(id)) continue;

                            try
                            {
                                // استعادة سجل واحد — لو نجح نزوّد restored وإلا skipped
                                var success = await RestoreEntityAsync(db, tableName, id, data, overwrite);
                                if (success) restored++;
                                else skipped++;
                            }
                            catch (Exception ex)
                            {
                                _log.LogWarning(ex, "Backup restore row failed in collection {Collection}", tableName);
                                result.Errors.Add($"A record in '{tableName}' could not be restored.");
                                skipped++;
                            }
                        }

                        result.Restored += restored;
                        result.Skipped += skipped;
                        result.Details.Add($"{tableName}: {restored} restored, {skipped} skipped");

                        // حفظ الجدول ده (جوه الـ transaction) — من غير SaveChanges مفيش حاجة بتتكتب فعلًا
                        if (tx != null)
                        {
                            await db.SaveChangesAsync();
                            db.ChangeTracker.Clear();
                        }
                    }
                    catch (Exception ex)
                    {
                        // فشل الجدول كله → rollback ورمي الخطأ
                        _log.LogError(ex, "Backup restore collection failed: {Collection}", tableName);
                        result.Errors.Add($"Collection '{tableName}' could not be restored.");
                        throw new InvalidDataException("A backup collection could not be restored.");
                    }
                }

                if (result.Errors.Count > 0)
                {
                    if (tx != null) await tx.RollbackAsync();
                    else db.ChangeTracker.Clear(); // no SaveChanges occurred for non-relational providers
                    result.Success = false;
                    result.Restored = 0;
                    result.Skipped = 0;
                    for (var index = 0; index < result.Details.Count; index++)
                        result.Details[index] = "Not committed: " + result.Details[index];
                    result.Details.Add("Rolled back: no changes were saved because of the errors above");
                }
                else
                {
                    if (tx != null) await tx.CommitAsync();
                    else await db.SaveChangesAsync();
                    result.Success = true;
                }
            }
            catch
            {
                // أي خطأ غير متوقع → rollback
                if (tx != null) await tx.RollbackAsync();
                throw;
            }
            finally
            {
                if (tx != null) await tx.DisposeAsync();
            }
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Backup restore failed for user {UserId}", userId);
            result.Success = false;
            // A failed restore is not committed. Preserve per-collection diagnostics,
            // but label them clearly so attempted rows are never mistaken for persisted rows.
            result.Restored = 0;
            result.Skipped = 0;
            for (var index = 0; index < result.Details.Count; index++)
                result.Details[index] = "Not committed: " + result.Details[index];
            result.Details.Add("Rolled back: no changes were committed because the restore failed.");
            result.Errors.Add("The restore could not be completed. Please contact an administrator.");
        }
        finally
        {
            // امسح الملف المؤقت في كل الأحوال
            // Best-effort cleanup of the temporary archive during restore.
            try { File.Delete(tempFilePath); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        sw.Stop();
        result.Duration = sw.Elapsed;

        // تسجيل العملية في الـ audit
        await _audit.LogAsync(
            action: "backup.restore",
            userId: userId,
            userRole: "superadmin",
            metadata: new
            {
                tables = orderedTables,
                restored = result.Restored,
                skipped = result.Skipped,
                errors = result.Errors.Count
            },
            severity: "critical");

        return result;
    }

    /// <summary>
    /// Restores a single row into its target table based on the row's <c>id</c> and data.
    /// </summary>
    /// <remarks>
    /// The composite <c>id</c> format must match the one produced by <see cref="ReadTableAsync"/>:
    /// <c>buildingId_adminUid</c>, <c>buildingId_monthKey_apartmentId</c>, etc.
    /// Returns <c>false</c> when the row already exists and <paramref name="overwrite"/> is
    /// <c>false</c>, or when the id cannot be parsed.
    /// </remarks>
    /// <param name="db">The active <see cref="AppDbContext"/> (shared across the whole restore).</param>
    /// <param name="tableName">The target collection name.</param>
    /// <param name="id">The row's (possibly composite) primary key.</param>
    /// <param name="data">The JSON payload of the entity.</param>
    /// <param name="overwrite">When <c>true</c>, the existing row is deleted before insertion.</param>
    /// <returns><c>true</c> when the row was restored; <c>false</c> when it was skipped.</returns>
    private async Task<bool> RestoreEntityAsync(
        AppDbContext db, string tableName, string id, JsonElement data, bool overwrite)
    {
        if (!BackupEntityTypes.TryGetValue(tableName, out var clrType)) return false;
        var entity = JsonSerializer.Deserialize(data.GetRawText(), clrType, RestoreJsonOptions);
        if (entity is null) return false;
        var metadata = db.Model.FindEntityType(clrType);
        var primaryKey = metadata?.FindPrimaryKey();
        if (metadata is null || primaryKey is null) return false;

        if (clrType == typeof(Data.Entities.PollBallotEntity))
        {
            var incomingBallot = (Data.Entities.PollBallotEntity)entity;
            var existingTokenHashes = await db.PollBallots.AsNoTracking()
                .Select(item => item.BallotTokenHash).ToListAsync();
            if (existingTokenHashes.Any(hash => hash.Length == incomingBallot.BallotTokenHash.Length &&
                CryptographicOperations.FixedTimeEquals(hash, incomingBallot.BallotTokenHash)))
                return false;
        }

        var incomingEntry = db.Entry(entity);
        var keyValues = primaryKey.Properties
            .Select(property => incomingEntry.Property(property.Name).CurrentValue).ToArray();
        if (keyValues.Any(value => value is null)) return false;
        var existing = await db.FindAsync(clrType, keyValues);
        if (existing is null)
        {
            db.Add(entity);
            return true;
        }

        // Append-only evidence may be restored when missing, but an existing row
        // must never be replaced, even when the caller requested overwrite.
        if (clrType == typeof(Data.Entities.AuditEventEntity) ||
            clrType == typeof(Data.Entities.PollBallotEntity) ||
            clrType == typeof(Data.Entities.PollLifecycleEventEntity) ||
            clrType == typeof(Data.Entities.BackupRetentionEventEntity))
            return false;

        if (!overwrite) return false;

        var existingEntry = db.Entry(existing);
        foreach (var property in metadata.GetProperties())
        {
            if (primaryKey.Properties.Contains(property) || property.IsConcurrencyToken ||
                property.ValueGenerated != Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never)
                continue;
            existingEntry.Property(property.Name).CurrentValue = incomingEntry.Property(property.Name).CurrentValue;
        }
        return true;
    }

    /// <summary>
    /// Determines whether a restore file path is the temporary file created by the preview step:
    /// directly inside the temp folder and named <c>restore-&lt;32 hex digits&gt;.zip</c>.
    /// </summary>
    private static bool IsSafeRestoreFile(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        try
        {
            var full = Path.GetFullPath(path);
            var dir = Path.GetDirectoryName(full)?.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return string.Equals(dir, temp, StringComparison.OrdinalIgnoreCase)
                && System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(full), @"^restore-[0-9a-fA-F]{32}\.zip$");
        }
        catch { return false; }
    }
}
