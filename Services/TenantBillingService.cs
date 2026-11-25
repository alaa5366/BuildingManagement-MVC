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
public sealed class TenantBillingService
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

    /// <summary>Loads read-only billing data for active tenant members; payment submission and proof access remain restricted to billing roles.</summary>
    public async Task<TenantBillingSummary?> GetBillingSummaryAsync(
        Guid tenantId, Guid accountId, CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var membership = await db.TenantMemberships.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.AccountId == accountId &&
                item.Status == TenantMembershipStatus.Active &&
                (item.Role == TenantMembershipRole.Owner || item.Role == TenantMembershipRole.Administrator || item.Role == TenantMembershipRole.BillingManager),
                cancellationToken);
        if (membership is null) return null;

        var tenant = await db.Tenants.AsNoTracking()
            .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
        if (tenant is null) return null;

        var subscription = await db.Subscriptions.AsNoTracking()
             .Where(item => item.TenantId == tenantId)
            .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
            .FirstOrDefaultAsync(cancellationToken);
        if (subscription is null) return null;

        var plan = await db.SubscriptionPlans.AsNoTracking()
            .SingleOrDefaultAsync(item => item.PlanId == subscription.PlanId, cancellationToken);
        if (plan is null) return null;

        var payments = await (
            from payment in db.ManualPayments.AsNoTracking()
            join proof in db.PaymentProofs.AsNoTracking() on payment.PaymentId equals proof.PaymentId into proofRows
            from proof in proofRows.DefaultIfEmpty()
            where payment.TenantId == tenantId
            orderby payment.SubmittedAtUtc descending
            select new TenantPaymentSummary(
                payment.PaymentId, payment.Amount, payment.CurrencyCode, payment.Method,
                payment.RequestedBillingCycle, payment.Status, payment.ExternalReference,
                payment.SubmittedAtUtc, payment.ReviewedAtUtc,
                proof == null || (membership.Role != TenantMembershipRole.Owner && membership.Role != TenantMembershipRole.BillingManager)
                    ? null : (Guid?)proof.PaymentProofId))
            .Take(50).ToListAsync(cancellationToken);

        var currentPrice = subscription.PriceAmount;

        var availablePlans = await db.SubscriptionPlans.AsNoTracking()
            .Where(item => item.IsActive)
            .OrderBy(item => item.SortOrder).ThenBy(item => item.Name)
            .Select(item => new TenantBillingPlanOption(item.PlanId, item.Name, item.CurrencyCode, item.MonthlyPrice, item.QuarterlyPrice, item.SemiAnnualPrice, item.AnnualPrice))
            .ToListAsync(cancellationToken);

        return new TenantBillingSummary(
            tenant.TenantId, tenant.Name, tenant.TenantKey, membership.Role.ToString(),
            subscription.Status, subscription.BillingCycle, plan.Name,
            plan.MonthlyPrice, plan.AnnualPrice, plan.QuarterlyPrice, plan.SemiAnnualPrice, currentPrice,
            subscription.CurrencyCode, subscription.CurrentPeriodStartUtc,
            subscription.CurrentPeriodEndUtc, subscription.TrialEndsAtUtc, payments, availablePlans);
    }

    private static decimal GetCyclePrice(SubscriptionPlanEntity plan, SubscriptionBillingCycle cycle) => cycle switch {
        SubscriptionBillingCycle.Monthly => plan.MonthlyPrice,
        SubscriptionBillingCycle.Quarterly => plan.QuarterlyPrice,
        SubscriptionBillingCycle.SemiAnnual => plan.SemiAnnualPrice,
        SubscriptionBillingCycle.Annual => plan.AnnualPrice,
        _ => 0m
    };

    private static DateTime AddBillingPeriod(DateTime start, SubscriptionBillingCycle cycle) => cycle switch {
        SubscriptionBillingCycle.Monthly => start.AddMonths(1),
        SubscriptionBillingCycle.Quarterly => start.AddMonths(3),
        SubscriptionBillingCycle.SemiAnnual => start.AddMonths(6),
        SubscriptionBillingCycle.Annual => start.AddYears(1),
        _ => throw new ArgumentOutOfRangeException(nameof(cycle))
    };

    /// <summary>Starts a new unpaid subscription after cancellation; access remains read-only until platform payment approval.</summary>
    public async Task<TenantSubscriptionOperationResult> StartNewSubscriptionAsync(
        Guid tenantId, Guid accountId, Guid planId, SubscriptionBillingCycle billingCycle,
        CancellationToken cancellationToken = default)
    {
        if (billingCycle is not (SubscriptionBillingCycle.Monthly or SubscriptionBillingCycle.Quarterly or SubscriptionBillingCycle.SemiAnnual or SubscriptionBillingCycle.Annual))
            return new(false, null, "InvalidBillingCycle");
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireSaasApplicationLockAsync(db, $"BuildingManagement:SaasTenant:{tenantId:N}", cancellationToken);
            var membership = await db.TenantMemberships.AsNoTracking().SingleOrDefaultAsync(item =>
                item.TenantId == tenantId && item.AccountId == accountId &&
                item.Status == TenantMembershipStatus.Active &&
                (item.Role == TenantMembershipRole.Owner || item.Role == TenantMembershipRole.BillingManager), cancellationToken);
            if (membership is null) return new(false, null, "BillingMembershipRequired");
            var tenant = await db.Tenants.SingleOrDefaultAsync(item =>
                item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
            if (tenant is null) return new(false, null, "TenantUnavailable");
            var latest = await db.Subscriptions.Where(item => item.TenantId == tenantId)
                .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId).FirstOrDefaultAsync(cancellationToken);
            if (latest is null || latest.Status != SubscriptionStatus.Cancelled)
                return new(false, null, "ReplacementSubscriptionNotAllowed");
            if (await db.ManualPayments.AnyAsync(item =>
                item.TenantId == tenantId && item.Status == ManualPaymentStatus.PendingReview, cancellationToken))
                return new(false, null, "PaymentAlreadyPending");
            var plan = await db.SubscriptionPlans.SingleOrDefaultAsync(
                item => item.PlanId == planId && item.IsActive, cancellationToken);
            if (plan is null) return new(false, null, "PlanUnavailable");
            var amount = GetCyclePrice(plan, billingCycle);
            if (amount <= 0m) return new(false, null, "NoPaymentDue");
            var now = DateTime.UtcNow;
            var earliestNextCreatedAt = latest.CreatedAtUtc.AddMilliseconds(1);
            if (now < earliestNextCreatedAt) now = earliestNextCreatedAt;
            var subscriptionId = Guid.NewGuid();
            var periodStart = now.AddDays(-1);
            db.Subscriptions.Add(new SubscriptionEntity
            {
                SubscriptionId = subscriptionId, TenantId = tenantId, PlanId = plan.PlanId,
                BillingCycle = billingCycle, Status = SubscriptionStatus.PastDue,
                PriceAmount = amount, CurrencyCode = plan.CurrencyCode, StartedAtUtc = now,
                CurrentPeriodStartUtc = periodStart, CurrentPeriodEndUtc = now,
                GraceEndsAtUtc = now, CreatedAtUtc = now
            });
            db.Licenses.Add(new LicenseEntity
            {
                LicenseId = Guid.NewGuid(), TenantId = tenantId, SubscriptionId = subscriptionId,
                LicenseCode = Convert.ToHexString(RandomNumberGenerator.GetBytes(24)),
                Status = LicenseStatus.Expired, IssuedAtUtc = now,
                ValidFromUtc = periodStart, ValidUntilUtc = now
            });
            db.TenantAuditEvents.Add(CreateAudit(tenantId, accountId, now,
                "Subscription.ReplacementStarted", "Subscription", subscriptionId.ToString("D"),
                $"previousSubscription={latest.SubscriptionId:D};plan={plan.Code};cycle={billingCycle};awaitingPaymentApproval"));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new(true, subscriptionId, null);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Concurrent replacement subscription start for tenant {TenantId}", tenantId);
            return new(false, null, "SubscriptionStartConflict");
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Replacement subscription start conflict for tenant {TenantId}", tenantId);
            return new(false, null, "SubscriptionStartConflict");
        }
    }
    /// <summary>
    /// Submits a payment request with a server-calculated amount and a private, signature-validated proof file.
    /// The browser never supplies the amount or currency.
    /// </summary>
    public async Task<ManualPaymentOperationResult> SubmitPaymentAsync(
        Guid tenantId,
        Guid accountId,
        SubscriptionBillingCycle billingCycle,
        ManualPaymentMethod method,
        string? externalReference,
        IFormFile? proofFile,
        CancellationToken cancellationToken = default)
    {
        if (billingCycle is not (SubscriptionBillingCycle.Monthly or SubscriptionBillingCycle.Quarterly or SubscriptionBillingCycle.SemiAnnual or SubscriptionBillingCycle.Annual))
            return new(false, null, "InvalidBillingCycle");
        if (!Enum.IsDefined(method)) return new(false, null, "InvalidPaymentMethod");
        if (proofFile is null || proofFile.Length <= 0 || proofFile.Length > MaxProofLength)
            return new(false, null, "InvalidProofFile");

        externalReference = string.IsNullOrWhiteSpace(externalReference) ? null : externalReference.Trim();
        if (externalReference?.Length > 160) return new(false, null, "InvalidExternalReference");

        var proofBytes = await ReadAndValidateProofAsync(proofFile, cancellationToken);
        if (proofBytes is null) return new(false, null, "UnsupportedProofFile");

        var paymentId = Guid.NewGuid();
        var proofId = Guid.NewGuid();
        var extension = proofBytes.Value.Extension;
        var storageFileName = Guid.NewGuid().ToString("N") + extension;
        var storageKey = string.Join("/", tenantId.ToString("N"), paymentId.ToString("N"), storageFileName);
        var absolutePath = ResolveStoragePath(storageKey);
        var directory = Path.GetDirectoryName(absolutePath)!;
        var fileCreated = false;

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireSaasApplicationLockAsync(db, $"BuildingManagement:SaasTenant:{tenantId:N}", cancellationToken);
            var membership = await db.TenantMemberships.AsNoTracking()
                .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.AccountId == accountId &&
                    item.Status == TenantMembershipStatus.Active &&
                    (item.Role == TenantMembershipRole.Owner || item.Role == TenantMembershipRole.BillingManager),
                cancellationToken);
            if (membership is null) return new(false, null, "BillingMembershipRequired");

            var tenant = await db.Tenants.AsNoTracking()
                .SingleOrDefaultAsync(item => item.TenantId == tenantId && item.Status == TenantStatus.Active, cancellationToken);
            if (tenant is null) return new(false, null, "TenantUnavailable");

            var subscription = await db.Subscriptions.Where(item => item.TenantId == tenantId)
                .OrderByDescending(item => item.CreatedAtUtc).ThenByDescending(item => item.SubscriptionId)
                .FirstOrDefaultAsync(cancellationToken);
            if (subscription is null || subscription.Status == SubscriptionStatus.Cancelled)
                return new(false, null, "SubscriptionUnavailable");
            if (subscription.Status is not (SubscriptionStatus.Trial or SubscriptionStatus.Active or
                SubscriptionStatus.PastDue or SubscriptionStatus.Suspended or SubscriptionStatus.Expired))
                return new(false, null, "SubscriptionUnavailable");

            if (await db.ManualPayments.AnyAsync(item =>
                item.SubscriptionId == subscription.SubscriptionId &&
                item.Status == ManualPaymentStatus.PendingReview, cancellationToken))
                return new(false, null, "PaymentAlreadyPending");

            if (externalReference is not null && await db.ManualPayments.AnyAsync(item =>
                item.TenantId == tenantId && item.ExternalReference == externalReference, cancellationToken))
                return new(false, null, "DuplicateExternalReference");

            var plan = await db.SubscriptionPlans.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PlanId == subscription.PlanId, cancellationToken);
            if (plan is null) return new(false, null, "PlanUnavailable");

            var amount = GetCyclePrice(plan, billingCycle);
            if (amount <= 0m) return new(false, null, "NoPaymentDue");

            Directory.CreateDirectory(directory);
            await File.WriteAllBytesAsync(absolutePath, proofBytes.Value.Bytes, cancellationToken);
            fileCreated = true;

            var now = DateTime.UtcNow;
            db.ManualPayments.Add(new ManualPaymentEntity
            {
                PaymentId = paymentId,
                TenantId = tenantId,
                SubscriptionId = subscription.SubscriptionId,
                Amount = amount,
                CurrencyCode = plan.CurrencyCode,
                Method = method,
                RequestedBillingCycle = billingCycle,
                Status = ManualPaymentStatus.PendingReview,
                ExternalReference = externalReference,
                SubmittedAtUtc = now,
                CreatedAtUtc = now
            });
            db.PaymentProofs.Add(new PaymentProofEntity
            {
                PaymentProofId = proofId,
                PaymentId = paymentId,
                StorageKey = storageKey,
                OriginalFileName = SafeOriginalFileName(proofFile.FileName),
                ContentType = proofBytes.Value.ContentType,
                LengthBytes = proofBytes.Value.Bytes.LongLength,
                Sha256 = Convert.ToHexString(SHA256.HashData(proofBytes.Value.Bytes)),
                UploadedAtUtc = now,
                UploadedByAccountId = accountId
            });
            db.TenantAuditEvents.Add(CreateAudit(tenantId, accountId, now,
                "Payment.Submitted", "ManualPayment", paymentId.ToString("D"),
                $"cycle={billingCycle};method={method};amount={amount.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)} {plan.CurrencyCode}"));

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _logger.LogInformation("Tenant {TenantId} submitted manual payment {PaymentId}", tenantId, paymentId);
            return new(true, paymentId, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Payment submission conflict for tenant {TenantId}", tenantId);
            return new(false, null, "PaymentSubmissionConflict");
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
        finally
        {
            if (fileCreated && !await db.ManualPayments.AsNoTracking().AnyAsync(item => item.PaymentId == paymentId, CancellationToken.None))
                TryDeleteFile(absolutePath);
        }
    }

    /// <summary>
    /// Approves or rejects one pending payment. Approval, subscription activation/renewal, license update
    /// and append-only audit events commit in one serializable transaction.
    /// </summary>
    public async Task<ManualPaymentOperationResult> ReviewPaymentAsync(
        Guid paymentId,
        Guid actorAccountId,
        bool approve,
        string? reviewNotes,
        CancellationToken cancellationToken = default)
    {
        reviewNotes = string.IsNullOrWhiteSpace(reviewNotes) ? null : reviewNotes.Trim();
        if (reviewNotes?.Length > 1000) return new(false, null, "ReviewNotesTooLong");

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        try
        {
            await AcquireSaasApplicationLockAsync(db, $"BuildingManagement:SaasPayment:{paymentId:N}", cancellationToken);
            var actorIsPlatformSuperAdmin = await (
                from assignment in db.UserRoleAssignments.AsNoTracking()
                join role in db.RoleDefinitions.AsNoTracking() on assignment.RoleKey equals role.RoleKey
                where assignment.AccountId == actorAccountId &&
                    assignment.RoleKey == "superadmin" &&
                    assignment.ScopeType == 0 &&
                    assignment.ScopeBuildingId == null &&
                    assignment.ScopeApartmentId == null &&
                    assignment.RevokedAtUtc == null &&
                    assignment.ValidFromUtc <= DateTime.UtcNow &&
                    (assignment.ValidToUtc == null || assignment.ValidToUtc > DateTime.UtcNow) &&
                    role.IsActive
                select assignment.RoleAssignmentId).AnyAsync(cancellationToken);
            if (!actorIsPlatformSuperAdmin) return new(false, null, "PlatformSuperAdminRequired");

            var payment = await db.ManualPayments.SingleOrDefaultAsync(item => item.PaymentId == paymentId, cancellationToken);
            if (payment is null) return new(false, null, "PaymentNotFound");
            if (payment.Status != ManualPaymentStatus.PendingReview) return new(false, null, "PaymentAlreadyReviewed");

            var tenant = await db.Tenants.SingleOrDefaultAsync(item => item.TenantId == payment.TenantId, cancellationToken);
            if (tenant is null || (approve && tenant.Status != TenantStatus.Active))
                return new(false, null, "TenantUnavailable");

            var now = DateTime.UtcNow;
            payment.ReviewedAtUtc = now;
            payment.ReviewedByAccountId = actorAccountId;
            payment.ReviewNotes = reviewNotes;
            payment.Status = approve ? ManualPaymentStatus.Approved : ManualPaymentStatus.Rejected;

            if (approve)
            {
                var subscription = await db.Subscriptions.SingleOrDefaultAsync(item =>
                    item.SubscriptionId == payment.SubscriptionId && item.TenantId == payment.TenantId, cancellationToken);
                if (subscription is null) return new(false, null, "SubscriptionUnavailable");
                if (subscription.Status is not (SubscriptionStatus.Trial or SubscriptionStatus.Active or SubscriptionStatus.PastDue or SubscriptionStatus.Suspended or SubscriptionStatus.Expired))
                    return new(false, null, "SubscriptionUnavailable");
                var license = await db.Licenses.SingleOrDefaultAsync(item =>
                    item.SubscriptionId == payment.SubscriptionId && item.TenantId == payment.TenantId, cancellationToken);
                if (license is null || license.Status == LicenseStatus.Revoked)
                    return new(false, null, "LicenseUnavailable");

                var wasTrial = subscription.Status == SubscriptionStatus.Trial || subscription.BillingCycle == SubscriptionBillingCycle.Trial;

                var periodStart = subscription.Status == SubscriptionStatus.Trial
                    ? now
                    : (subscription.CurrentPeriodEndUtc > now ? subscription.CurrentPeriodEndUtc : now);
                if (payment.RequestedBillingCycle is not (SubscriptionBillingCycle.Monthly or SubscriptionBillingCycle.Quarterly or SubscriptionBillingCycle.SemiAnnual or SubscriptionBillingCycle.Annual))
                    return new(false, null, "InvalidBillingCycle");

                var periodEnd = AddBillingPeriod(periodStart, payment.RequestedBillingCycle);
                subscription.BillingCycle = payment.RequestedBillingCycle;
                subscription.Status = SubscriptionStatus.Active;
                subscription.PriceAmount = payment.Amount;
                subscription.CurrencyCode = payment.CurrencyCode;
                subscription.CurrentPeriodStartUtc = periodStart;
                subscription.CurrentPeriodEndUtc = periodEnd;
                subscription.GraceEndsAtUtc = null;

                license.Status = LicenseStatus.Active;
                license.ValidFromUtc = periodStart;
                license.ValidUntilUtc = periodEnd;
                license.RevokedAtUtc = null;
                license.RevocationReason = null;

                db.TenantAuditEvents.Add(CreateAudit(payment.TenantId, actorAccountId, now,
                    "Payment.Approved", "ManualPayment", payment.PaymentId.ToString("D"), reviewNotes));
                db.TenantAuditEvents.Add(CreateAudit(payment.TenantId, actorAccountId, now,
                    wasTrial ? "Subscription.TrialConvertedToPaid" : "Subscription.Renewed",
                    "Subscription", subscription.SubscriptionId.ToString("D"),
                    $"cycle={payment.RequestedBillingCycle};periodEnd={periodEnd:O}"));
                db.TenantAuditEvents.Add(CreateAudit(payment.TenantId, actorAccountId, now,
                    "License.ActivatedOrRenewed", "License", license.LicenseId.ToString("D"), $"validUntil={periodEnd:O}"));
            }
            else
            {
                db.TenantAuditEvents.Add(CreateAudit(payment.TenantId, actorAccountId, now,
                    "Payment.Rejected", "ManualPayment", payment.PaymentId.ToString("D"), reviewNotes));
            }

            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            _logger.LogInformation("Platform actor {ActorId} {Decision} payment {PaymentId}",
                actorAccountId, approve ? "approved" : "rejected", paymentId);
            return new(true, paymentId, null);
        }
        catch (DbUpdateException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            _logger.LogWarning(ex, "Payment review conflict for payment {PaymentId}", paymentId);
            return new(false, null, "PaymentReviewConflict");
        }
    }

    /// <summary>Returns a payment proof only when the caller is its tenant member or a platform SuperAdmin.</summary>
    public async Task<PaymentProofDownload?> GetProofDownloadAsync(
        Guid paymentProofId,
        Guid? tenantId,
        Guid? accountId,
        bool isPlatformSuperAdmin,
        CancellationToken cancellationToken = default)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var proof = await (
            from item in db.PaymentProofs.AsNoTracking()
            join payment in db.ManualPayments.AsNoTracking() on item.PaymentId equals payment.PaymentId
            where item.PaymentProofId == paymentProofId &&
                (isPlatformSuperAdmin || (tenantId.HasValue && accountId.HasValue &&
                    payment.TenantId == tenantId.Value &&
                    db.Tenants.Any(tenant => tenant.TenantId == tenantId.Value && tenant.Status == TenantStatus.Active) &&
                    db.TenantMemberships.Any(member => member.TenantId == tenantId.Value &&
                        member.AccountId == accountId.Value && member.Status == TenantMembershipStatus.Active &&
                        (member.Role == TenantMembershipRole.Owner || member.Role == TenantMembershipRole.BillingManager))))
            select new { item.StorageKey, item.ContentType, item.OriginalFileName })
            .SingleOrDefaultAsync(cancellationToken);
        if (proof is null) return null;
        var path = ResolveStoragePath(proof.StorageKey);
        if (!File.Exists(path)) return null;
        return new PaymentProofDownload(path, proof.ContentType, proof.OriginalFileName);
    }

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
