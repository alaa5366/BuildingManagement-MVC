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
public sealed partial class TargetWalletReadService
{
    private readonly IDbContextFactory<AppDbContext> _factory;

    public TargetWalletReadService(IDbContextFactory<AppDbContext> factory) => _factory = factory;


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

