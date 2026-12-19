using System.Data;
using System.Security.Cryptography;
using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>Customer-facing billing summary for one tenant.</summary>
public sealed record TenantBillingSummary(
    Guid TenantId,
    string TenantName,
    string TenantKey,
    string TenantRole,
    SubscriptionStatus SubscriptionStatus,
    SubscriptionBillingCycle BillingCycle,
    string PlanName,
    decimal MonthlyPrice,
    decimal AnnualPrice,
    decimal QuarterlyPrice,
    decimal SemiAnnualPrice,
    decimal CurrentPrice,
    string CurrencyCode,
    DateTime PeriodStartUtc,
    DateTime PeriodEndUtc,
    DateTime? TrialEndsAtUtc,
    IReadOnlyList<TenantPaymentSummary> Payments,
    IReadOnlyList<TenantBillingPlanOption> AvailablePlans);

/// <summary>Safe payment history item without private storage paths.</summary>
public sealed record TenantPaymentSummary(
    Guid PaymentId,
    decimal Amount,
    string CurrencyCode,
    ManualPaymentMethod Method,
    SubscriptionBillingCycle BillingCycle,
    ManualPaymentStatus Status,
    string? ExternalReference,
    DateTime SubmittedAtUtc,
    DateTime? ReviewedAtUtc,
    Guid? PaymentProofId);

/// <summary>Validated private payment-proof metadata and storage path for an authorized download.</summary>
public sealed record PaymentProofDownload(string FilePath, string ContentType, string DownloadName);

/// <summary>Active plan and server-calculated prices available for a replacement subscription.</summary>
public sealed record TenantBillingPlanOption(Guid PlanId, string Name, string CurrencyCode, decimal MonthlyPrice, decimal QuarterlyPrice, decimal SemiAnnualPrice, decimal AnnualPrice);

/// <summary>Result of starting a replacement subscription after cancellation.</summary>
public sealed record TenantSubscriptionOperationResult(bool Success, Guid? SubscriptionId, string? Error);

/// <summary>Result of a manual payment submission or review operation.</summary>
public sealed record ManualPaymentOperationResult(bool Success, Guid? PaymentId, string? Error);

/// <summary>
/// Owns tenant-scoped manual payment submission and platform-supervised review.
/// Payment proof files are private, content-signature checked and never stored under web root.
/// </summary>
public sealed partial class TenantBillingService
{
    private const long MaxProofLength = 10 * 1024 * 1024;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<TenantBillingService> _logger;
    private readonly string _proofRoot;

    /// <summary>Initializes the tenant billing service.</summary>
    public TenantBillingService(
        IDbContextFactory<AppDbContext> dbFactory,
        IWebHostEnvironment environment,
        ILogger<TenantBillingService> logger)
    {
        _dbFactory = dbFactory;
        _environment = environment;
        _logger = logger;
        _proofRoot = Path.GetFullPath(Path.Combine(environment.ContentRootPath, "App_Data", "Private", "PaymentProofs"));
        var webRoot = Path.GetFullPath(environment.WebRootPath ?? Path.Combine(environment.ContentRootPath, "wwwroot"));
        if (_proofRoot.StartsWith(webRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(_proofRoot, webRoot, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Payment proof storage must remain outside the public web root.");
    }

    private static DateTime AddBillingPeriod(DateTime start, SubscriptionBillingCycle cycle) => cycle switch {
        SubscriptionBillingCycle.Monthly => start.AddMonths(1),
        SubscriptionBillingCycle.Quarterly => start.AddMonths(3),
        SubscriptionBillingCycle.SemiAnnual => start.AddMonths(6),
        SubscriptionBillingCycle.Annual => start.AddYears(1),
        _ => throw new ArgumentOutOfRangeException(nameof(cycle))
    };

    private static async Task AcquireSaasApplicationLockAsync(
        AppDbContext db, string resource, CancellationToken cancellationToken)
    {
        if (!db.Database.IsSqlServer()) return;

        await db.Database.ExecuteSqlInterpolatedAsync(
            $"DECLARE @lockResult int; EXEC @lockResult = sys.sp_getapplock @Resource = {resource}, @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 15000; IF @lockResult < 0 THROW 51000, N'Unable to acquire SaaS transaction lock.', 1;",
            cancellationToken);
    }

    private async Task<(byte[] Bytes, string Extension, string ContentType)?> ReadAndValidateProofAsync(
        IFormFile file, CancellationToken cancellationToken)
    {
        await using var stream = file.OpenReadStream();
        using var memory = new MemoryStream();
        await stream.CopyToAsync(memory, cancellationToken);
        var bytes = memory.ToArray();
        if (bytes.Length == 0 || bytes.Length > MaxProofLength) return null;

        if (bytes.Length >= 8 && bytes.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }))
            return (bytes, ".png", "image/png");
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return (bytes, ".jpg", "image/jpeg");
        if (bytes.Length >= 5 && Encoding.ASCII.GetString(bytes, 0, 5) == "%PDF-")
            return (bytes, ".pdf", "application/pdf");
        return null;
    }

    private string ResolveStoragePath(string storageKey)
    {
        var segments = storageKey.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length != 3 ||
            !Guid.TryParseExact(segments[0], "N", out _) ||
            !Guid.TryParseExact(segments[1], "N", out _) ||
            segments[2].Length != 36 ||
            segments[2].Any(character => !(char.IsAsciiLetterOrDigit(character) || character == '.' || character == '-')))
            throw new InvalidOperationException("Invalid private payment proof storage key.");

        var fullPath = Path.GetFullPath(Path.Combine(new[] { _proofRoot }.Concat(segments).ToArray()));
        if (!fullPath.StartsWith(_proofRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Payment proof path escaped its private storage root.");
        return fullPath;
    }

    private static string SafeOriginalFileName(string fileName)
    {
        var name = Path.GetFileName(fileName);
        var cleaned = new string(name.Where(character => !char.IsControl(character)).Take(255).ToArray());
        return string.IsNullOrWhiteSpace(cleaned) ? "payment-proof" : cleaned;
    }

    private static TenantAuditEventEntity CreateAudit(
        Guid tenantId, Guid actorAccountId, DateTime occurredAtUtc,
        string eventType, string resourceType, string resourceReference, string? details) => new()
    {
        TenantAuditEventId = Guid.NewGuid(),
        TenantId = tenantId,
        ActorAccountId = actorAccountId,
        OccurredAtUtc = occurredAtUtc,
        EventType = eventType,
        ResourceType = resourceType,
        ResourceReference = resourceReference,
        CorrelationId = Guid.NewGuid().ToString("N")
    };

    private void TryDeleteFile(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) { _logger.LogError(ex, "Failed to clean up an orphaned payment proof file."); }
    }
}
