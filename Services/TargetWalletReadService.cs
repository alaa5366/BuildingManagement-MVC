using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Read-only wallet projection from the canonical financial periods, payment deposits and posted ledger.
/// This service never reads or mutates legacy monthly finance aggregates.
/// </summary>
public sealed class TargetWalletReadService
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public TargetWalletReadService(IDbContextFactory<AppDbContext> factory) => _factory = factory;

    /// <summary>Gets the context required to submit a wallet transaction.</summary>
    public async Task<TargetWalletSubmissionContext?> GetSubmissionContextAsync(
        string buildingId,
        string periodKey,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));
        ValidateMonth(periodKey, nameof(periodKey));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var periodId = await db.FinancialPeriods.AsNoTracking()
            .Where(p => p.BuildingId == buildingId && p.PeriodKey == periodKey &&
                p.Status != FinancialPeriodStatus.Closed)
            .Select(p => (Guid?)p.PeriodId)
            .SingleOrDefaultAsync(cancellationToken);
        if (periodId is null) return null;

        var currencyCode = await db.BuildingSettings.AsNoTracking()
            .Where(settings => settings.BuildingId == buildingId)
            .Select(settings => settings.Currency)
            .SingleOrDefaultAsync(cancellationToken) ?? "EGP";

        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3 ||
            currencyCode.Any(c => !char.IsAsciiLetter(c)))
            throw new InvalidOperationException("The building currency configuration is invalid.");

        return new TargetWalletSubmissionContext(periodId.Value, currencyCode.ToUpperInvariant());
    }


    /// <summary>Checks deposit ownership before a mobile administrator acts on a deposit identifier.</summary>
    public async Task<bool> DepositBelongsToBuildingAsync(
        string buildingId, Guid paymentDepositId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || paymentDepositId == Guid.Empty) return false;
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.PaymentDeposits.AsNoTracking().AnyAsync(
            deposit => deposit.BuildingId == buildingId && deposit.PaymentDepositId == paymentDepositId,
            cancellationToken);
    }

    /// <summary>Gets pending wallet submissions for a building.</summary>
    public async Task<IReadOnlyList<TargetPendingDeposit>> GetPendingForBuildingAsync(
        string buildingId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId) || buildingId.Length > 64)
            throw new ArgumentException("A valid building scope is required.", nameof(buildingId));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var rows = await (
            from deposit in db.PaymentDeposits.AsNoTracking()
            join period in db.FinancialPeriods.AsNoTracking()
                on deposit.PeriodId equals period.PeriodId
            join apartment in db.Apartments.AsNoTracking()
                on new { deposit.BuildingId, deposit.ApartmentId }
                equals new { apartment.BuildingId, ApartmentId = apartment.Id }
            where deposit.BuildingId == buildingId &&
                deposit.Status == PaymentDepositStatus.Pending &&
                period.BuildingId == buildingId
            orderby deposit.SubmittedAtUtc descending, deposit.PaymentDepositId descending
            select new
            {
                deposit.PaymentDepositId,
                deposit.ApartmentId,
                deposit.Amount,
                deposit.CurrencyCode,
                deposit.Note,
                deposit.ReceiptMetadataJson,
                deposit.SubmittedAtUtc,
                period.PeriodKey,
                apartment.Number,
                apartment.Label
            }).ToListAsync(cancellationToken);

        return rows.Select(row => new TargetPendingDeposit(
            row.PaymentDepositId,
            row.ApartmentId,
            row.Number,
            row.Label,
            row.Amount,
            row.CurrencyCode,
            row.Note ?? "",
            DeserializeReceipt(row.ReceiptMetadataJson),
            row.SubmittedAtUtc,
            row.PeriodKey)).ToList();
    }

    /// <summary>Gets the building data required by wallet views.</summary>
    public async Task<Building?> GetBuildingShellAsync(
        string buildingId,
        string? apartmentId = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var source = await db.Buildings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Id == buildingId, cancellationToken);
        if (source is null) return null;

        var floors = await db.Floors.AsNoTracking()
            .Where(item => item.BuildingId == buildingId)
            .OrderBy(item => item.SortOrder)
            .ToListAsync(cancellationToken);
        var apartmentQuery = db.Apartments.AsNoTracking()
            .Where(item => item.BuildingId == buildingId);
        if (!string.IsNullOrWhiteSpace(apartmentId))
            apartmentQuery = apartmentQuery.Where(item => item.Id == apartmentId);
        var apartments = await apartmentQuery
            .OrderBy(item => item.Number)
            .ToListAsync(cancellationToken);

        return new Building
        {
            Id = source.Id,
            BuildingNumber = source.BuildingNumber,
            Name = source.Name,
            LogoUrl = source.LogoUrl,
            AdminWhatsapp = source.AdminWhatsapp,
            RowVersion = source.RowVersion,
            PaymentInfo = new PaymentInfo
            {
                Label = source.PaymentLabel,
                AccountNumber = source.PaymentAccountNumber,
                Phone = source.PaymentPhone,
                Notes = source.PaymentNotes
            },
            FloorsCount = floors.Count,
            ApartmentsCount = apartments.Count,
            Floors = floors.Select(item => new Floor
            {
                Id = item.Id,
                Label = item.Label,
                Order = item.SortOrder,
                Deleted = item.IsDeleted,
                DeletedAtUtc = item.DeletedAtUtc,
                DeletedBy = item.DeletedBy
            }).ToList(),
            Apartments = apartments.Select(item => new Apartment
            {
                Id = item.Id,
                FloorId = item.FloorId,
                Number = item.Number,
                Owner = item.Owner,
                Phone = item.Phone,
                MonthlyFee = item.MonthlyFee,
                Pin = item.Pin,
                Closed = item.IsClosed,
                Label = item.Label,
                Email = item.Email,
                Notes = item.Notes,
                OpenDate = item.OpenDate?.ToString("yyyy-MM-dd") ?? "",
                CloseDate = item.CloseDate?.ToString("yyyy-MM-dd"),
                Disabled = item.IsDisabled,
                DisabledReason = item.DisabledReason,
                Deleted = item.IsDeleted,
                DeletedAtUtc = item.DeletedAtUtc,
                DeletedBy = item.DeletedBy
            }).ToList()
        };
    }

    /// <summary>Resolves the building identifier associated with an apartment.</summary>
    public async Task<string?> FindBuildingIdByApartmentAsync(
        string apartmentId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(apartmentId) || apartmentId.Length > 64)
            throw new ArgumentException("A valid apartment id is required.", nameof(apartmentId));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var buildingIds = await db.Apartments.AsNoTracking()
            .Where(apartment => apartment.Id == apartmentId)
            .Select(apartment => apartment.BuildingId)
            .Distinct()
            .Take(2)
            .ToListAsync(cancellationToken);

        // Apartment ids are building-scoped; never guess when more than one
        // building contains the supplied id.
        return buildingIds.Count == 1 ? buildingIds[0] : null;
    }

    /// <summary>Gets the available financial period keys.</summary>
    public async Task<IReadOnlyList<string>> GetFinancialPeriodKeysAsync(
        string buildingId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.FinancialPeriods.AsNoTracking()
            .Where(period => period.BuildingId == buildingId)
            .Select(period => period.PeriodKey)
            .Distinct()
            .OrderBy(key => key)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Gets wallet totals for the requested financial period.</summary>
    public async Task<IReadOnlyDictionary<string, TargetWalletPeriodTotals>> GetPeriodTotalsAsync(
        string buildingId,
        IReadOnlyCollection<string> monthKeys,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));
        ArgumentNullException.ThrowIfNull(monthKeys);
        if (monthKeys.Count > 600)
            throw new ArgumentOutOfRangeException(nameof(monthKeys), "At most 600 report months can be queried.");
        foreach (var monthKey in monthKeys)
            ValidateMonth(monthKey, nameof(monthKeys));

        var keys = monthKeys.Distinct(StringComparer.Ordinal).ToList();
        if (keys.Count == 0)
            return new Dictionary<string, TargetWalletPeriodTotals>(StringComparer.Ordinal);

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var currencyCode = await db.BuildingSettings.AsNoTracking()
            .Where(settings => settings.BuildingId == buildingId)
            .Select(settings => settings.Currency)
            .SingleOrDefaultAsync(cancellationToken) ?? "EGP";
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3 ||
            currencyCode.Any(character => !char.IsAsciiLetter(character)))
            throw new InvalidOperationException("Building currency configuration is invalid.");
        currencyCode = currencyCode.ToUpperInvariant();

        var rows = await (
            from entry in db.LedgerEntries.AsNoTracking()
            join transaction in db.LedgerTransactions.AsNoTracking()
                on entry.LedgerTransactionId equals transaction.LedgerTransactionId
            join period in db.FinancialPeriods.AsNoTracking()
                on entry.PeriodId equals period.PeriodId
            where entry.BuildingId == buildingId && transaction.BuildingId == buildingId &&
                period.BuildingId == buildingId && keys.Contains(period.PeriodKey) &&
                entry.CurrencyCode == currencyCode &&
                transaction.Status == LedgerTransactionStatus.Posted
            select new
            {
                period.PeriodKey,
                entry.EntryKind,
                transaction.SourceType,
                entry.SignedAmount
            }).ToListAsync(cancellationToken);

        var result = new Dictionary<string, TargetWalletPeriodTotals>(StringComparer.Ordinal);
        foreach (var monthKey in keys)
        {
            var monthRows = rows.Where(row => row.PeriodKey == monthKey).ToList();
            var collected = monthRows.Where(row =>
                row.EntryKind == LedgerEntryKind.Deposit ||
                row.EntryKind == LedgerEntryKind.Reversal && row.SourceType == "PaymentDepositReversal")
                .Sum(row => row.SignedAmount);
            var expenseNet = monthRows.Where(row =>
                row.EntryKind == LedgerEntryKind.ExpenseAllocation ||
                row.EntryKind == LedgerEntryKind.Reversal && row.SourceType == "ExpenseReversal")
                .Sum(row => row.SignedAmount);
            var revenues = monthRows.Where(row =>
                row.EntryKind == LedgerEntryKind.RevenueAllocation ||
                row.EntryKind == LedgerEntryKind.Reversal && row.SourceType == "RevenueReversal")
                .Sum(row => row.SignedAmount);
            result[monthKey] = new TargetWalletPeriodTotals(
                collected, -expenseNet, revenues);
        }

        return result;
    }

    /// <summary>
    /// Gets the current building-local financial period, creating the month when it has not
    /// yet been provisioned. A closed period is never reopened by this read path.
    /// </summary>
    public async Task<string> GetCurrentPeriodKeyAsync(
        string buildingId,
        DateTimeOffset? utcNow = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));

        var now = utcNow ?? DateTimeOffset.UtcNow;
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        await using var transaction = db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(System.Data.IsolationLevel.Serializable, cancellationToken)
            : null;

        var periods = await db.FinancialPeriods.AsNoTracking()
            .Where(period => period.BuildingId == buildingId)
            .OrderByDescending(period => period.PeriodKey)
            .Select(period => new { period.PeriodKey, period.TimeZoneId, period.StartsAtUtc, period.EndsAtUtc })
            .ToListAsync(cancellationToken);

        var activePeriod = periods.FirstOrDefault(period =>
            now.UtcDateTime >= period.StartsAtUtc && now.UtcDateTime < period.EndsAtUtc);
        if (activePeriod is not null)
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return activePeriod.PeriodKey;
        }

        // Preserve the building's established accounting time zone. New buildings use
        // the application's Egypt default until a building-specific zone is configured.
        var timeZoneId = periods.FirstOrDefault()?.TimeZoneId;
        if (string.IsNullOrWhiteSpace(timeZoneId))
            timeZoneId = "Africa/Cairo";

        TimeZoneInfo timeZone;
        try
        {
            timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
        }
        catch (TimeZoneNotFoundException ex)
        {
            throw new InvalidOperationException("The building financial period has an unknown time zone.", ex);
        }
        catch (InvalidTimeZoneException ex)
        {
            throw new InvalidOperationException("The building financial period time zone is invalid.", ex);
        }

        var localNow = TimeZoneInfo.ConvertTime(now, timeZone);
        var monthKey = localNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (periods.Any(period => string.Equals(period.PeriodKey, monthKey, StringComparison.Ordinal)))
        {
            if (transaction is not null)
                await transaction.CommitAsync(cancellationToken);
            return monthKey;
        }

        if (!await db.Buildings.AsNoTracking().AnyAsync(building => building.Id == buildingId, cancellationToken))
            throw new InvalidOperationException("The requested building does not exist.");

        var localStart = DateTime.SpecifyKind(
            new DateTime(localNow.Year, localNow.Month, 1), DateTimeKind.Unspecified);
        var localEnd = localStart.AddMonths(1);
        var period = new FinancialPeriodEntity
        {
            PeriodId = Guid.NewGuid(),
            BuildingId = buildingId,
            PeriodKey = monthKey,
            TimeZoneId = timeZoneId,
            Status = FinancialPeriodStatus.Open,
            StartsAtUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone),
            EndsAtUtc = TimeZoneInfo.ConvertTimeToUtc(localEnd, timeZone),
            CreatedAtUtc = now.UtcDateTime
        };

        db.FinancialPeriods.Add(period);
        await db.SaveChangesAsync(cancellationToken);
        if (transaction is not null)
            await transaction.CommitAsync(cancellationToken);

        return monthKey;
    }

    /// <summary>Gets the number of financial periods for the requested scope.</summary>
    public async Task<int> GetFinancialPeriodCountAsync(
        string buildingId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));
        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        return await db.FinancialPeriods.AsNoTracking()
            .Where(period => period.BuildingId == buildingId)
            .Select(period => period.PeriodKey)
            .Distinct()
            .CountAsync(cancellationToken);
    }

    /// <summary>Builds the administrator wallet snapshot for the requested scope.</summary>
    public async Task<TargetWalletAdminSnapshot> GetAdminSnapshotAsync(
        string buildingId,
        string month,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));
        ValidateMonth(month, nameof(month));

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        var currencyCode = await db.BuildingSettings.AsNoTracking()
            .Where(settings => settings.BuildingId == buildingId)
            .Select(settings => settings.Currency)
            .SingleOrDefaultAsync(cancellationToken) ?? "EGP";
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3 ||
            currencyCode.Any(c => !char.IsAsciiLetter(c)))
            throw new InvalidOperationException("Building currency configuration is invalid.");
        currencyCode = currencyCode.ToUpperInvariant();

        var periodsThroughMonth = db.FinancialPeriods.AsNoTracking()
            .Where(p => p.BuildingId == buildingId && string.Compare(p.PeriodKey, month) <= 0);
        var balancePeriodIds = await periodsThroughMonth.Select(p => p.PeriodId).ToListAsync(cancellationToken);

        var balanceRows = await (
            from entry in db.LedgerEntries.AsNoTracking()
            join transaction in db.LedgerTransactions.AsNoTracking()
                on entry.LedgerTransactionId equals transaction.LedgerTransactionId
            where entry.BuildingId == buildingId && balancePeriodIds.Contains(entry.PeriodId)
                && entry.CurrencyCode == currencyCode && transaction.BuildingId == buildingId
                && transaction.Status == LedgerTransactionStatus.Posted
            group entry by entry.ApartmentId into apartmentEntries
            select new { ApartmentId = apartmentEntries.Key, Balance = apartmentEntries.Sum(x => x.SignedAmount) }
        ).ToListAsync(cancellationToken);
        var balances = balanceRows.ToDictionary(x => x.ApartmentId, x => x.Balance, StringComparer.Ordinal);

        var currentPeriodIds = await db.FinancialPeriods.AsNoTracking()
            .Where(p => p.BuildingId == buildingId && p.PeriodKey == month)
            .Select(p => p.PeriodId)
            .ToListAsync(cancellationToken);

        var currentEntries = await (
            from entry in db.LedgerEntries.AsNoTracking()
            join transaction in db.LedgerTransactions.AsNoTracking()
                on entry.LedgerTransactionId equals transaction.LedgerTransactionId
            where entry.BuildingId == buildingId && currentPeriodIds.Contains(entry.PeriodId)
                && entry.CurrencyCode == currencyCode && transaction.BuildingId == buildingId
                && transaction.Status == LedgerTransactionStatus.Posted
            select new { entry.EntryKind, entry.SignedAmount, transaction.SourceType }
        ).ToListAsync(cancellationToken);

        var pendingRows = await (
            from deposit in db.PaymentDeposits.AsNoTracking()
            join period in db.FinancialPeriods.AsNoTracking() on deposit.PeriodId equals period.PeriodId
            where deposit.BuildingId == buildingId && deposit.Status == PaymentDepositStatus.Pending
                && deposit.CurrencyCode == currencyCode
            orderby deposit.SubmittedAtUtc descending, deposit.PaymentDepositId descending
            select new
            {
                deposit.PaymentDepositId, deposit.ApartmentId, deposit.Amount, deposit.Note,
                deposit.ReceiptMetadataJson, deposit.SubmittedAtUtc, period.PeriodKey
            }
        ).ToListAsync(cancellationToken);

        var pending = pendingRows.Select(deposit => new TargetPendingWalletDeposit(
            new Deposit
            {
                Id = deposit.PaymentDepositId.ToString("D"),
                Number = deposit.PaymentDepositId.ToString("N")[..8].ToUpperInvariant(),
                AptId = deposit.ApartmentId,
                Amount = deposit.Amount,
                Note = deposit.Note ?? "",
                Receipt = DeserializeReceipt(deposit.ReceiptMetadataJson),
                Status = "pending",
                CreatedAt = deposit.SubmittedAtUtc.ToString("O"),
                CreatedBy = ""
            },
            deposit.ApartmentId,
            deposit.PeriodKey)).ToList();

        // Keep the receipt discoverable after a pending submission is confirmed,
        // cancelled or reversed. The pending queue alone is not a durable history.
        var historyRows = await (
            from deposit in db.PaymentDeposits.AsNoTracking()
            join period in db.FinancialPeriods.AsNoTracking()
                on deposit.PeriodId equals period.PeriodId
            join apartment in db.Apartments.AsNoTracking()
                on new { deposit.BuildingId, deposit.ApartmentId }
                equals new { apartment.BuildingId, ApartmentId = apartment.Id }
            where deposit.BuildingId == buildingId &&
                deposit.CurrencyCode == currencyCode &&
                deposit.Status != PaymentDepositStatus.Pending &&
                period.BuildingId == buildingId
            orderby (deposit.ConfirmedAtUtc ?? deposit.CancelledAtUtc ?? deposit.SubmittedAtUtc) descending,
                deposit.PaymentDepositId descending
            select new
            {
                deposit.PaymentDepositId,
                deposit.ApartmentId,
                apartment.Number,
                apartment.Label,
                deposit.Amount,
                deposit.Note,
                deposit.Status,
                deposit.ReceiptMetadataJson,
                deposit.SubmittedAtUtc,
                deposit.ConfirmedAtUtc,
                deposit.CancelledAtUtc,
                deposit.ResolutionReason,
                period.PeriodKey
            }).Take(100).ToListAsync(cancellationToken);

        var history = historyRows.Select(deposit => new TargetPendingWalletDeposit(
            new Deposit
            {
                Id = deposit.PaymentDepositId.ToString("D"),
                Number = deposit.PaymentDepositId.ToString("N")[..8].ToUpperInvariant(),
                AptId = deposit.ApartmentId,
                Amount = deposit.Amount,
                Note = deposit.ResolutionReason ?? deposit.Note ?? "",
                Receipt = DeserializeReceipt(deposit.ReceiptMetadataJson),
                Status = deposit.Status.ToString().ToLowerInvariant(),
                CreatedAt = deposit.SubmittedAtUtc.ToString("O"),
                ConfirmedAt = deposit.ConfirmedAtUtc?.ToString("O"),
                CancelledAt = deposit.CancelledAtUtc?.ToString("O")
            },
            deposit.ApartmentId,
            deposit.PeriodKey)).ToList();

        var periodDepositRows = await db.PaymentDeposits.AsNoTracking()
            .Where(d => d.BuildingId == buildingId && currentPeriodIds.Contains(d.PeriodId) && d.CurrencyCode == currencyCode)
            .Select(d => new { d.Status, d.Amount })
            .ToListAsync(cancellationToken);

        var totals = (
            Collected: currentEntries.Where(entry =>
                entry.EntryKind == LedgerEntryKind.Deposit ||
                entry.EntryKind == LedgerEntryKind.Reversal && entry.SourceType == "PaymentDepositReversal")
                .Sum(entry => entry.SignedAmount),
            Expenses: -currentEntries.Where(entry =>
                entry.EntryKind == LedgerEntryKind.ExpenseAllocation ||
                entry.EntryKind == LedgerEntryKind.Reversal && entry.SourceType == "ExpenseReversal")
                .Sum(entry => entry.SignedAmount),
            Revenues: currentEntries.Where(entry =>
                entry.EntryKind == LedgerEntryKind.RevenueAllocation ||
                entry.EntryKind == LedgerEntryKind.Reversal && entry.SourceType == "RevenueReversal")
                .Sum(entry => entry.SignedAmount),
            OpenCount: periodDepositRows.Count(d => d.Status == PaymentDepositStatus.Pending),
            ClosedCount: periodDepositRows.Count(d => d.Status is PaymentDepositStatus.Confirmed or PaymentDepositStatus.Cancelled or PaymentDepositStatus.Reversed),
            Balance: currentEntries.Sum(e => e.SignedAmount),
            TotalWallet: balances.Values.Sum());

        return new TargetWalletAdminSnapshot(balances, pending, history, totals);
    }

    /// <summary>Gets apartment details used by wallet operations.</summary>
    public async Task<TargetWalletSnapshot> GetApartmentAsync(
        string buildingId,
        string apartmentId,
        string? fromMonth = null,
        string? toMonth = null,
        string? currencyCode = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(buildingId))
            throw new ArgumentException("Building is required.", nameof(buildingId));
        if (string.IsNullOrWhiteSpace(apartmentId))
            throw new ArgumentException("Apartment is required.", nameof(apartmentId));
        ValidateMonth(fromMonth, nameof(fromMonth));
        ValidateMonth(toMonth, nameof(toMonth));
        if (fromMonth is not null && toMonth is not null &&
            string.CompareOrdinal(fromMonth, toMonth) > 0)
            throw new ArgumentException("The starting month cannot be after the ending month.");

        await using var db = await _factory.CreateDbContextAsync(cancellationToken);
        currencyCode ??= await db.BuildingSettings.AsNoTracking()
            .Where(settings => settings.BuildingId == buildingId)
            .Select(settings => settings.Currency)
            .SingleOrDefaultAsync(cancellationToken) ?? "EGP";
        if (string.IsNullOrWhiteSpace(currencyCode) || currencyCode.Length != 3 ||
            currencyCode.Any(c => !char.IsAsciiLetter(c)))
            throw new ArgumentException("Currency code must contain exactly three ASCII letters.", nameof(currencyCode));
        currencyCode = currencyCode.ToUpperInvariant();

        var periodQuery = db.FinancialPeriods.AsNoTracking()
            .Where(p => p.BuildingId == buildingId);
        if (fromMonth is not null) periodQuery = periodQuery.Where(p => string.Compare(p.PeriodKey, fromMonth) >= 0);
        if (toMonth is not null) periodQuery = periodQuery.Where(p => string.Compare(p.PeriodKey, toMonth) <= 0);

        var periodIds = await periodQuery.Select(p => p.PeriodId).ToListAsync(cancellationToken);

        // The displayed balance is cumulative through the selected end month.
        // A statement range may start later, but earlier posted movements still
        // contribute to the apartment's carried-forward balance.
        var balancePeriodQuery = db.FinancialPeriods.AsNoTracking()
            .Where(p => p.BuildingId == buildingId);
        if (toMonth is not null)
            balancePeriodQuery = balancePeriodQuery.Where(p => string.Compare(p.PeriodKey, toMonth) <= 0);
        var balancePeriodIds = await balancePeriodQuery
            .Select(p => p.PeriodId)
            .ToListAsync(cancellationToken);

        var cumulativeBalance = await (
            from entry in db.LedgerEntries.AsNoTracking()
            join transaction in db.LedgerTransactions.AsNoTracking()
                on entry.LedgerTransactionId equals transaction.LedgerTransactionId
            where entry.BuildingId == buildingId && entry.ApartmentId == apartmentId
                && balancePeriodIds.Contains(entry.PeriodId)
                && transaction.BuildingId == buildingId
                && transaction.Status == LedgerTransactionStatus.Posted
                && entry.CurrencyCode == currencyCode
            select (decimal?)entry.SignedAmount)
            .SumAsync(cancellationToken) ?? 0m;

        var posted = await (
            from entry in db.LedgerEntries.AsNoTracking()
            join transaction in db.LedgerTransactions.AsNoTracking()
                on entry.LedgerTransactionId equals transaction.LedgerTransactionId
            join originalRow in db.LedgerTransactions.AsNoTracking()
                on transaction.ReversesTransactionId equals (Guid?)originalRow.LedgerTransactionId into originalRows
            from original in originalRows.DefaultIfEmpty()
            join depositRow in db.PaymentDeposits.AsNoTracking()
                on (Guid?)transaction.LedgerTransactionId equals depositRow.PostedTransactionId into depositRows
            from deposit in depositRows.DefaultIfEmpty()
            where entry.BuildingId == buildingId && entry.ApartmentId == apartmentId
                && periodIds.Contains(entry.PeriodId)
                && transaction.BuildingId == buildingId
                && transaction.Status == LedgerTransactionStatus.Posted
                && entry.CurrencyCode == currencyCode
            orderby entry.EffectiveAtUtc descending, entry.LedgerEntryId descending
            select new
            {
                entry.LedgerEntryId,
                entry.EntryKind,
                OriginalKind = original == null ? (LedgerTransactionKind?)null : original.Kind,
                entry.SignedAmount,
                entry.CurrencyCode,
                entry.Description,
                entry.EffectiveAtUtc,
                DepositPaymentId = deposit == null ? (Guid?)null : deposit.PaymentDepositId,
                DepositStatus = deposit == null ? (PaymentDepositStatus?)null : deposit.Status,
                DepositNote = deposit == null ? null : deposit.Note,
                ReceiptMetadataJson = deposit == null ? null : deposit.ReceiptMetadataJson
            }).ToListAsync(cancellationToken);

        var pendingRows = await db.PaymentDeposits.AsNoTracking()
            .Where(d => d.BuildingId == buildingId && d.ApartmentId == apartmentId
                && periodIds.Contains(d.PeriodId) && d.Status == PaymentDepositStatus.Pending
                && d.CurrencyCode == currencyCode)
            .OrderByDescending(d => d.SubmittedAtUtc)
            .Select(d => new
            {
                d.PaymentDepositId,
                d.ApartmentId,
                d.Amount,
                d.Note,
                d.ReceiptMetadataJson,
                d.SubmittedAtUtc
            })
            .ToListAsync(cancellationToken);

        var pending = pendingRows.Select(d => new Deposit
        {
            Id = d.PaymentDepositId.ToString("D"),
            Number = d.PaymentDepositId.ToString("N")[..8].ToUpperInvariant(),
            AptId = d.ApartmentId,
            Amount = d.Amount,
            Note = d.Note ?? "",
            Receipt = DeserializeReceipt(d.ReceiptMetadataJson),
            Status = "pending",
            CreatedAt = d.SubmittedAtUtc.ToString("O"),
            CreatedBy = ""
        }).ToList();

        var transactions = posted.Select(entry =>
        {
            var receipt = DeserializeReceipt(entry.ReceiptMetadataJson);
            return new WalletTransactionVm
            {
                Type = ToLegacyType(entry.EntryKind, entry.OriginalKind),
                Status = entry.DepositStatus == PaymentDepositStatus.Reversed ? "reversed" : "confirmed",
                Id = entry.LedgerEntryId.ToString("D"),
                Number = entry.DepositPaymentId is Guid paymentDepositId
                    ? paymentDepositId.ToString("N")[..8].ToUpperInvariant()
                    : "",
                Amount = entry.SignedAmount,
                Note = entry.DepositNote ?? entry.Description ?? "",
                ReceiptDepositId = HasUsableReceipt(entry.ReceiptMetadataJson) ? entry.DepositPaymentId : null,
                CreatedAt = entry.EffectiveAtUtc.ToString("O")
            };
        }).ToList();

        // Cancelled submissions do not create ledger entries, but remain part of
        // the resident's financial history and must still be visible in statements.
        var cancelled = await db.PaymentDeposits.AsNoTracking()
            .Where(d => d.BuildingId == buildingId && d.ApartmentId == apartmentId
                && periodIds.Contains(d.PeriodId) && d.Status == PaymentDepositStatus.Cancelled
                && d.CurrencyCode == currencyCode)
            .OrderByDescending(d => d.CancelledAtUtc)
            .Select(d => new
            {
                d.PaymentDepositId,
                d.Amount,
                d.ResolutionReason,
                d.ReceiptMetadataJson,
                OccurredAtUtc = d.CancelledAtUtc ?? d.SubmittedAtUtc
            })
            .ToListAsync(cancellationToken);

        transactions.AddRange(cancelled.Select(deposit => new WalletTransactionVm
        {
            Type = "deposit",
            Status = "cancelled",
            Id = deposit.PaymentDepositId.ToString("D"),
            Amount = deposit.Amount,
            Note = string.IsNullOrWhiteSpace(deposit.ResolutionReason)
                ? "Deposit cancelled"
                : deposit.ResolutionReason,
            ReceiptDepositId = HasUsableReceipt(deposit.ReceiptMetadataJson) ? deposit.PaymentDepositId : null,
            CreatedAt = deposit.OccurredAtUtc.ToString("O")
        }));

        transactions = transactions
            .OrderByDescending(item => item.CreatedAt, StringComparer.Ordinal)
            .ThenByDescending(item => item.Id, StringComparer.Ordinal)
            .ToList();

        return new TargetWalletSnapshot(
            cumulativeBalance,
            transactions,
            pending);
    }

    private static async Task<HashSet<string>> GetReversedSourceIdsAsync(
        AppDbContext db,
        string buildingId,
        string sourceType,
        CancellationToken cancellationToken)
    {
        var sourceKeys = await (
            from original in db.LedgerTransactions.AsNoTracking()
            join reversal in db.LedgerTransactions.AsNoTracking()
                on original.LedgerTransactionId equals reversal.ReversesTransactionId
            where original.BuildingId == buildingId && original.SourceSystem == "application" &&
                  original.SourceType == sourceType && original.Status == LedgerTransactionStatus.Posted &&
                  reversal.BuildingId == buildingId && reversal.Kind == LedgerTransactionKind.Reversal &&
                  reversal.Status == LedgerTransactionStatus.Posted
            select original.SourceKey)
            .ToListAsync(cancellationToken);

        return sourceKeys.Where(key => !string.IsNullOrWhiteSpace(key))
            .Select(key => Guid.TryParse(key, out var id) ? id.ToString("N") : key!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static bool HasUsableReceipt(string? json)
    {
        var receipt = DeserializeReceipt(json);
        return receipt is { Success: true } && !string.IsNullOrWhiteSpace(receipt.Path);
    }
    private static ReceiptData? DeserializeReceipt(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonSerializer.Deserialize<ReceiptData>(json); }
        catch (JsonException) { return null; }
    }

    private static string ToLegacyType(LedgerEntryKind kind, LedgerTransactionKind? originalKind = null) => kind switch
    {
        LedgerEntryKind.Deposit => "deposit",
        LedgerEntryKind.MonthlyCharge => "monthly_fee_due",
        LedgerEntryKind.ExpenseAllocation => "expense",
        LedgerEntryKind.RevenueAllocation => "revenue",
        LedgerEntryKind.WalletAdjustment => "adjustment",
        LedgerEntryKind.OpeningBalance => "carry_over",
        LedgerEntryKind.Reversal when originalKind == LedgerTransactionKind.Expense => "expense",
        LedgerEntryKind.Reversal when originalKind == LedgerTransactionKind.Revenue => "revenue",
        LedgerEntryKind.Reversal => "adjustment",
        _ => "adjustment"
    };

    private static void ValidateMonth(string? month, string parameterName)
    {
        if (month is null) return;
        if (month.Length != 7 ||
            !DateOnly.TryParseExact(month + "-01", "yyyy-MM-dd",
                System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.None, out _))
            throw new ArgumentException("Month must use yyyy-MM format.", parameterName);
    }
}

    /// <summary>Represents an apartment wallet balance, transaction history, and pending deposits.</summary>
public sealed record TargetWalletSnapshot(
    decimal Balance,
    IReadOnlyList<WalletTransactionVm> Transactions,
    IReadOnlyList<Deposit> PendingDeposits);

    /// <summary>Contains the financial period and currency used for a wallet submission.</summary>
public sealed record TargetWalletSubmissionContext(Guid PeriodId, string CurrencyCode);

    /// <summary>Represents a pending deposit with its apartment and period details.</summary>
public sealed record TargetPendingDeposit(
    Guid PaymentDepositId,
    string ApartmentId,
    int ApartmentNumber,
    string ApartmentLabel,
    decimal Amount,
    string CurrencyCode,
    string Note,
    ReceiptData? Receipt,
    DateTime SubmittedAtUtc,
    string PeriodKey);

    /// <summary>Pairs a pending wallet deposit with its apartment and month.</summary>
public sealed record TargetPendingWalletDeposit(Deposit Deposit, string ApartmentId, string MonthKey);

    /// <summary>Contains the collected, expense, and revenue totals for a wallet period.</summary>
public sealed record TargetWalletPeriodTotals(
    decimal Collected,
    decimal Expenses,
    decimal Revenues);

    /// <summary>Contains the balances, pending deposits, and totals shown in wallet administration.</summary>
public sealed record TargetWalletAdminSnapshot(
    IReadOnlyDictionary<string, decimal> Balances,
    IReadOnlyList<TargetPendingWalletDeposit> PendingDeposits,
    IReadOnlyList<TargetPendingWalletDeposit> DepositHistory,
    (decimal Collected, decimal Expenses, decimal Revenues, int OpenCount, int ClosedCount, decimal Balance, decimal TotalWallet) Totals);

