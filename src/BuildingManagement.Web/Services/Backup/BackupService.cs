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

/// <summary>
/// Exports database collections as JSON/ZIP backups and restores them, with a preview step.
/// </summary>
/// <remarks>
/// The service works against the <see cref="AppDbContext"/> through
/// <see cref="IDbContextFactory{TContext}"/> so that every operation gets its own short-lived
/// context. All restore operations are wrapped in a database transaction when the provider is
/// relational (SQL Server in production) and fall back to plain execution for in-memory providers
/// used by tests.
/// </remarks>
public partial class BackupService
{
    private sealed record RestoreSession(string Path, string UserId, DateTime ExpiresAtUtc, string Sha256);
    private static readonly ConcurrentDictionary<string, RestoreSession> RestoreSessions = new();
    private static readonly object RestoreSessionsLock = new();
    private static readonly TimeSpan RestoreSessionLifetime = TimeSpan.FromMinutes(20);
    private const int MaxActiveRestoreSessions = 10;
    private const int MaxActiveRestoreSessionsPerUser = 2;
    private const long MaxArchiveBytes = 100L * 1024 * 1024;
    private readonly IDbContextFactory<AppDbContext> _sqlFactory;
    private readonly IAuditLogger _audit;
    private readonly ILogger<BackupService> _log;

    /// <summary>
    /// Gets the map of known collection names to their localized display labels.
    /// </summary>
    /// <remarks>
    /// The order of this dictionary defines the display order in the UI and is also used by
    /// <see cref="GetStatsAsync"/> to enumerate collections.
    /// </remarks>
    private static Dictionary<string, string> KnownTables => new(StringComparer.Ordinal)
    {
        ["buildings"] = "العمارات",
        ["buildingSettings"] = "إعدادات العمارات",
        ["floors"] = "الأدوار",
        ["apartments"] = "الشقق",
        ["financialCategories"] = "التصنيفات المالية",
        ["savedWhatsAppTemplates"] = "قوالب واتساب",
        ["persons"] = "الأشخاص",
        ["userAccounts"] = "حسابات المستخدمين",
        ["userCredentials"] = "بيانات الاعتماد",
        ["userTwoFactorSettings"] = "إعدادات التحقق الثنائي",
        ["userRecoveryCodes"] = "رموز الاسترداد",
        ["roleDefinitions"] = "تعريفات الأدوار",
        ["rolePermissions"] = "صلاحيات الأدوار",
        ["userRoleAssignments"] = "تعيينات الأدوار",
        ["apartmentOwnerships"] = "ملكية الشقق",
        ["apartmentOccupancies"] = "إشغال الشقق",
        ["apartmentAccessGrants"] = "صلاحيات الوصول للشقق",
        ["accountPermissionOverrides"] = "استثناءات الصلاحيات",
        ["legacyIdentityMaps"] = "خرائط ربط الهوية التاريخية",
        ["personPhoneChangeRequests"] = "طلبات تغيير الهاتف",
        ["globalApplicationSettings"] = "الإعدادات العامة",
        ["protectedIntegrationSecrets"] = "أسرار التكامل المشفرة",
        ["auditEvents"] = "أحداث التدقيق",
        ["qrCapabilities"] = "صلاحيات رموز QR",
        ["qrCapabilityUses"] = "استخدامات رموز QR",
        ["mediaDevices"] = "أجهزة المراقبة",
        ["mediaDeviceChannels"] = "قنوات الكاميرات",
        ["mediaCredentialReferences"] = "مراجع بيانات اعتماد أجهزة المراقبة",
        ["mediaProvisioningOperations"] = "عمليات تجهيز أجهزة المراقبة",
        ["mediaAccessSessions"] = "جلسات الوصول للكاميرات",
        ["backupJobs"] = "عمليات النسخ الاحتياطي",
        ["backupArtifacts"] = "ملفات النسخ الاحتياطي",
        ["backupRetentionEvents"] = "أحداث الاحتفاظ بالنسخ",
        ["restoreOperations"] = "عمليات الاستعادة",
        ["backupScheduleConfigurations"] = "جدولة النسخ الاحتياطي",
        ["financialPeriods"] = "الفترات المالية",
        ["paymentDeposits"] = "الإيداعات",
        ["ledgerTransactions"] = "المعاملات المالية",
        ["ledgerEntries"] = "قيود دفتر الأستاذ",
        ["financialSourceLinks"] = "روابط مصادر المعاملات",
        ["financialAllocationBatches"] = "دفعات التوزيع المالي",
        ["financialAllocationLines"] = "بنود التوزيع المالي",
        ["financialReconciliationRuns"] = "عمليات المطابقة المالية",
        ["financialReconciliationDifferences"] = "فروق المطابقة المالية",
        ["invoiceIssues"] = "مشكلات الفواتير",
        ["pollDefinitions"] = "استطلاعات الرأي",
        ["pollChoiceOptions"] = "خيارات الاستطلاعات",
        ["pollVotingPolicies"] = "سياسات التصويت",
        ["pollEligibility"] = "أهلية التصويت",
        ["pollBallots"] = "بطاقات التصويت",
        ["pollLifecycleEvents"] = "أحداث دورة الاستطلاع",
        ["maintenanceRequests"] = "طلبات الصيانة",
        ["maintenanceAssignments"] = "تعيينات الصيانة",
        ["maintenanceComments"] = "تعليقات الصيانة",
        ["maintenanceAttachments"] = "مرفقات الصيانة",
        ["maintenanceStatusEvents"] = "أحداث حالة الصيانة",
        ["maintenanceLedgerLinks"] = "روابط الصيانة المالية",
        ["notificationMessages"] = "رسائل الإشعارات",
        ["notificationRecipients"] = "مستلمو الإشعارات",
        ["notificationDeliveries"] = "تسليم الإشعارات",
        ["notificationReadStates"] = "حالات قراءة الإشعارات",
        ["notificationPreferences"] = "تفضيلات الإشعارات",
        ["presenceSessions"] = "جلسات الحضور",
        ["presenceHeartbeats"] = "نبضات الحضور",
        ["languages"] = "اللغات",
        ["translationEntries"] = "مفاتيح الترجمة",
        ["translationValues"] = "قيم الترجمة"
    };

    private static readonly IReadOnlyDictionary<string, Type> BackupEntityTypes =
        new Dictionary<string, Type>(StringComparer.Ordinal)
        {
            ["buildings"] = typeof(Data.Entities.BuildingEntity),
            ["buildingSettings"] = typeof(Data.Entities.BuildingSettingsEntity),
            ["floors"] = typeof(Data.Entities.FloorEntity),
            ["apartments"] = typeof(Data.Entities.ApartmentEntity),
            ["financialCategories"] = typeof(Data.Entities.FinancialCategoryEntity),
            ["savedWhatsAppTemplates"] = typeof(Data.Entities.SavedWhatsAppTemplateEntity),
            ["persons"] = typeof(Data.Entities.PersonEntity),
            ["userAccounts"] = typeof(Data.Entities.UserAccountEntity),
            ["userCredentials"] = typeof(Data.Entities.UserCredentialEntity),
            ["userTwoFactorSettings"] = typeof(Data.Entities.UserTwoFactorSettingEntity),
            ["userRecoveryCodes"] = typeof(Data.Entities.UserRecoveryCodeEntity),
            ["roleDefinitions"] = typeof(Data.Entities.RoleDefinitionEntity),
            ["rolePermissions"] = typeof(Data.Entities.RolePermissionEntity),
            ["userRoleAssignments"] = typeof(Data.Entities.UserRoleAssignmentEntity),
            ["apartmentOwnerships"] = typeof(Data.Entities.ApartmentOwnershipEntity),
            ["apartmentOccupancies"] = typeof(Data.Entities.ApartmentOccupancyEntity),
            ["apartmentAccessGrants"] = typeof(Data.Entities.ApartmentAccessGrantEntity),
            ["accountPermissionOverrides"] = typeof(Data.Entities.AccountPermissionOverrideEntity),
            ["legacyIdentityMaps"] = typeof(Data.Entities.LegacyIdentityMapEntity),
            ["personPhoneChangeRequests"] = typeof(Data.Entities.PersonPhoneChangeRequestEntity),
            ["globalApplicationSettings"] = typeof(Data.Entities.GlobalApplicationSettingsEntity),
            ["protectedIntegrationSecrets"] = typeof(Data.Entities.ProtectedIntegrationSecretEntity),
            ["auditEvents"] = typeof(Data.Entities.AuditEventEntity),
            ["qrCapabilities"] = typeof(Data.Entities.QrCapabilityEntity),
            ["qrCapabilityUses"] = typeof(Data.Entities.QrCapabilityUseEntity),
            ["mediaDevices"] = typeof(Data.Entities.MediaDeviceEntity),
            ["mediaDeviceChannels"] = typeof(Data.Entities.MediaDeviceChannelEntity),
            ["mediaCredentialReferences"] = typeof(Data.Entities.MediaCredentialReferenceEntity),
            ["mediaProvisioningOperations"] = typeof(Data.Entities.MediaProvisioningOperationEntity),
            ["mediaAccessSessions"] = typeof(Data.Entities.MediaAccessSessionEntity),
            ["backupJobs"] = typeof(Data.Entities.BackupJobEntity),
            ["backupArtifacts"] = typeof(Data.Entities.BackupArtifactEntity),
            ["backupRetentionEvents"] = typeof(Data.Entities.BackupRetentionEventEntity),
            ["restoreOperations"] = typeof(Data.Entities.RestoreOperationEntity),
            ["backupScheduleConfigurations"] = typeof(Data.Entities.BackupScheduleConfigurationEntity),
            ["financialPeriods"] = typeof(Data.Entities.FinancialPeriodEntity),
            ["paymentDeposits"] = typeof(Data.Entities.PaymentDepositEntity),
            ["ledgerTransactions"] = typeof(Data.Entities.LedgerTransactionEntity),
            ["ledgerEntries"] = typeof(Data.Entities.LedgerEntryEntity),
            ["financialSourceLinks"] = typeof(Data.Entities.FinancialSourceLinkEntity),
            ["financialAllocationBatches"] = typeof(Data.Entities.FinancialAllocationBatchEntity),
            ["financialAllocationLines"] = typeof(Data.Entities.FinancialAllocationLineEntity),
            ["financialReconciliationRuns"] = typeof(Data.Entities.FinancialReconciliationRunEntity),
            ["financialReconciliationDifferences"] = typeof(Data.Entities.FinancialReconciliationDifferenceEntity),
            ["invoiceIssues"] = typeof(Data.Entities.InvoiceIssueEntity),
            ["pollDefinitions"] = typeof(Data.Entities.PollEntity),
            ["pollChoiceOptions"] = typeof(Data.Entities.PollOptionEntity),
            ["pollVotingPolicies"] = typeof(Data.Entities.PollVotingPolicyEntity),
            ["pollEligibility"] = typeof(Data.Entities.PollEligibilityEntity),
            ["pollBallots"] = typeof(Data.Entities.PollBallotEntity),
            ["pollLifecycleEvents"] = typeof(Data.Entities.PollLifecycleEventEntity),
            ["maintenanceRequests"] = typeof(Data.Entities.MaintenanceRequestEntity),
            ["maintenanceAssignments"] = typeof(Data.Entities.MaintenanceAssignmentEntity),
            ["maintenanceComments"] = typeof(Data.Entities.MaintenanceCommentEntity),
            ["maintenanceAttachments"] = typeof(Data.Entities.MaintenanceAttachmentEntity),
            ["maintenanceStatusEvents"] = typeof(Data.Entities.MaintenanceStatusEventEntity),
            ["maintenanceLedgerLinks"] = typeof(Data.Entities.MaintenanceLedgerLinkEntity),
            ["notificationMessages"] = typeof(Data.Entities.NotificationMessageEntity),
            ["notificationRecipients"] = typeof(Data.Entities.NotificationRecipientEntity),
            ["notificationDeliveries"] = typeof(Data.Entities.NotificationDeliveryEntity),
            ["notificationReadStates"] = typeof(Data.Entities.NotificationReadStateEntity),
            ["notificationPreferences"] = typeof(Data.Entities.NotificationPreferenceEntity),
            ["presenceSessions"] = typeof(Data.Entities.PresenceSessionEntity),
            ["presenceHeartbeats"] = typeof(Data.Entities.PresenceHeartbeatEntity),
            ["languages"] = typeof(Data.Entities.LanguageEntity),
            ["translationEntries"] = typeof(Data.Entities.TranslationEntryEntity),
            ["translationValues"] = typeof(Data.Entities.TranslationValueEntity)
        };
    private static readonly JsonSerializerOptions RestoreJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// Initializes a new instance of the <see cref="BackupService"/> class.
    /// </summary>
    /// <param name="sqlFactory">Factory used to create short-lived <see cref="AppDbContext"/> instances.</param>
    /// <param name="audit">Audit logger used to record backup/restore actions.</param>
    /// <param name="log">Logger for diagnostic and warning messages.</param>
    public BackupService(
        IDbContextFactory<AppDbContext> sqlFactory,
        IAuditLogger audit,
        ILogger<BackupService> log)
    {
        _sqlFactory = sqlFactory;
        _audit = audit;
        _log = log;
    }

    /// <summary>
    /// Reads all rows of the given table as a list of <c>{ id, data }</c> dictionaries.
    /// </summary>
    /// <remarks>
    /// The <c>id</c> value is either the entity's primary key or a composite key joined
    /// with underscores (for tables whose primary key is made of several columns). The
    /// composite-key format is the one expected by <see cref="RestoreEntityAsync"/>.
    /// </remarks>
    /// <param name="tableName">The collection name to read.</param>
    /// <returns>A list of row dictionaries, one per entity.</returns>
    private async Task<List<Dictionary<string, object>>> ReadTableAsync(string tableName)
    {
        if (!BackupEntityTypes.TryGetValue(tableName, out var clrType))
            throw new InvalidOperationException($"Unknown backup collection: {tableName}");
        await using var db = await _sqlFactory.CreateDbContextAsync();
        var entityType = db.Model.FindEntityType(clrType)
            ?? throw new InvalidOperationException($"Entity {clrType.Name} is not mapped.");
        var rows = await QuerySet(db, clrType).AsNoTracking().ToListAsync();
        var result = new List<Dictionary<string, object>>(rows.Count);
        foreach (var row in rows)
            result.Add(ToDict(db, BuildEntityKey(db, entityType, row), row));
        return result;
    }
    /// <summary>
    /// Wraps an entity into the <c>{ id, data }</c> shape used inside backup JSON files.
    /// </summary>
    /// <param name="db">The active database context used to read entity values.</param>
    /// <param name="id">The (possibly composite) primary key of the entity.</param>
    /// <param name="entity">The entity instance.</param>
    /// <returns>A dictionary with the row id and the serialized entity data.</returns>
    private static Dictionary<string, object> ToDict(AppDbContext db, string id, object entity)
    {
        var entry = db.Entry(entity);
        var data = new Dictionary<string, object?>();
        foreach (var property in entry.Metadata.GetProperties())
            data[property.Name] = entry.Property(property.Name).CurrentValue;
        return new Dictionary<string, object>
        {
            ["id"] = id,
            ["data"] = data
        };
    }

    private static string BuildEntityKey(AppDbContext db, Microsoft.EntityFrameworkCore.Metadata.IEntityType entityType, object entity)
    {
        var key = entityType.FindPrimaryKey()
            ?? throw new InvalidOperationException($"Entity {entityType.ClrType.Name} has no primary key.");
        var entry = db.Entry(entity);
        return string.Join("_", key.Properties.Select(property =>
            Convert.ToString(entry.Property(property.Name).CurrentValue, CultureInfo.InvariantCulture) ?? ""));
    }
    /// <summary>
    /// Adds a text file to the given ZIP archive.
    /// </summary>
    /// <param name="zip">The target ZIP archive.</param>
    /// <param name="fileName">The name of the entry inside the archive.</param>
    /// <param name="content">The UTF-8 text content.</param>
    private static void AddFileToZip(ZipArchive zip, string fileName, string content)
    {
        var entry = zip.CreateEntry(fileName, CompressionLevel.Optimal);
        using var stream = entry.Open();
        var bytes = Encoding.UTF8.GetBytes(content);
        stream.Write(bytes, 0, bytes.Length);
    }

    private static IQueryable<object> QuerySet(AppDbContext db, Type entityType)
    {
        var setMethod = typeof(DbContext).GetMethods()
            .Single(method => method.Name == nameof(DbContext.Set)
                && method.IsGenericMethodDefinition && method.GetParameters().Length == 0);
        var query = (IQueryable)setMethod.MakeGenericMethod(entityType).Invoke(db, null)!;
        return query.Cast<object>();
    }
    private static void ApplyOrAdd<T>(AppDbContext db, Microsoft.EntityFrameworkCore.DbSet<T> set, T? existing, T entity) where T : class
    {
        if (existing != null) db.Entry(existing).CurrentValues.SetValues(entity);
        else set.Add(entity);
    }

    private static string EncodeTranslationValueId(string key, string cultureCode) =>
        $"{Convert.ToBase64String(Encoding.UTF8.GetBytes(key))}.{Convert.ToBase64String(Encoding.UTF8.GetBytes(cultureCode))}";

    private static (string Key, string CultureCode)? DecodeTranslationValueId(string id)
    {
        var separator = id.IndexOf('.');
        if (separator <= 0 || separator == id.Length - 1 || id.IndexOf('.', separator + 1) >= 0)
            return null;
        try
        {
            var key = Encoding.UTF8.GetString(Convert.FromBase64String(id[..separator]));
            var cultureCode = Encoding.UTF8.GetString(Convert.FromBase64String(id[(separator + 1)..]));
            return string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(cultureCode)
                ? null
                : (key, cultureCode);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
