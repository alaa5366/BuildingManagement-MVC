using System.Text.RegularExpressions;
using BuildingManagementMvc.Models;

namespace BuildingManagementMvc.Services;

// ترجمة حرفية لـ js/core/wallet.js + js/core/deposits.js
/// <summary>
/// Core wallet logic: monthly expense/revenue distribution, deposits workflow, carry-over and apartment balances.
/// </summary>
public partial class WalletService
{

    /// <summary>
    /// Returns the current month key.
    /// </summary>
    public static string CurrentMonthKey() => DateTime.UtcNow.ToString("yyyy-MM");

    // -------- Deposits --------
    /// <summary>
    /// Returns the next deposit number.
    /// </summary>
    public string NextDepositNumber(Building building, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var maxNum = 0;
        foreach (var d in m.Deposits)
        {
            var match = Regex.Match(d.Number ?? "", @"^D(\d+)$");
            if (match.Success) maxNum = Math.Max(maxNum, int.Parse(match.Groups[1].Value));
        }
        return "D" + (maxNum + 1).ToString("D3");
    }

    /// <summary>
    /// Creates a pending deposit (payment) for an apartment. It does not affect the balance until an admin confirms it.
    /// </summary>
    public Deposit CreateDeposit(Building building, string aptId, decimal amount, string? note,
     string createdBy, string monthKey, ReceiptData? receipt = null)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Deposit amount must be greater than zero.");
        if (!building.Apartments.Any(a => a.Id == aptId)) throw new ArgumentException("Apartment not found.", nameof(aptId));
        var m = GetOrCreateMonth(building, monthKey);
        var deposit = new Deposit
        {
            Id = "dep-" + Guid.NewGuid().ToString("N"),
            Number = NextDepositNumber(building, monthKey),
            AptId = aptId,
            Amount = amount,
            Note = note ?? "",
            Status = "pending",
            CreatedAt = DateTime.UtcNow.ToString("o"),
            CreatedBy = createdBy,
            Receipt = receipt
        };
        m.Deposits.Add(deposit);
        return deposit;
    }

    /// <summary>
    /// Confirms a pending deposit so that it counts toward the apartment's balance. Returns <c>null</c> when the deposit does not exist.
    /// </summary>
    public Deposit? ConfirmDeposit(Building building, string depositId, string confirmedBy, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var d = m.Deposits.FirstOrDefault(x => x.Id == depositId);
        if (d == null || !string.Equals(d.Status, "pending", StringComparison.OrdinalIgnoreCase)) return null;
        d.Status = "confirmed";
        d.ConfirmedAt = DateTime.UtcNow.ToString("o");
        d.ConfirmedBy = confirmedBy;
        return d;
    }

    /// <summary>
    /// Cancels a pending deposit and records the reason. Returns <c>null</c> when the deposit does not exist.
    /// </summary>
    public Deposit? CancelDeposit(Building building, string depositId, string cancelledBy, string? reason, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var d = m.Deposits.FirstOrDefault(x => x.Id == depositId);
        if (d == null || !string.Equals(d.Status, "pending", StringComparison.OrdinalIgnoreCase)) return null;
        d.Status = "cancelled";
        d.CancelledAt = DateTime.UtcNow.ToString("o");
        d.CancelledBy = cancelledBy;
        d.CancelledReason = reason ?? "";
        return d;
    }

    /// <summary>
    /// Edits the amount and note of a pending deposit and records the change in its edit history. Throws <see cref="InvalidOperationException"/> for non-pending deposits or non-positive amounts.
    /// </summary>
    public Deposit? UpdatePendingDeposit(
        Building building,
        string depositId,
        string monthKey,
        decimal newAmount,
        string newNote,
        string reason,
        string updatedBy)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var d = m.Deposits.FirstOrDefault(x => x.Id == depositId);
        if (d == null) return null;

        if (d.Status != "pending")
            throw new InvalidOperationException(Loc.T("A_Confirmed_Or_Cancelled_Payment_Cannot"));

        if (newAmount <= 0)
            throw new InvalidOperationException(Loc.T("The_Amount_Must_Be_Greater_Than"));

        var editEntry = new DepositEditEntry
        {
            Ts = DateTime.UtcNow.ToString("o"),
            By = updatedBy,
            Reason = reason,
            OldAmount = d.Amount,
            NewAmount = newAmount,
            OldNote = d.Note,
            NewNote = newNote
        };

        d.EditHistory ??= new List<DepositEditEntry>();
        d.EditHistory.Add(editEntry);

        d.Amount = newAmount;
        d.Note = newNote;
        d.UpdatedAt = DateTime.UtcNow.ToString("o");
        d.UpdatedBy = updatedBy;
        d.UpdateReason = reason;

        return d;
    }

    /// <summary>
    /// Sums the confirmed deposits of an apartment in a month. Pending and cancelled deposits are ignored.
    /// </summary>
    public decimal TotalConfirmedDeposits(Building building, string aptId, string monthKey)
    {
        if (!building.Months.TryGetValue(monthKey, out var m)) return 0;
        return m.Deposits.Where(d => d.AptId == aptId && d.Status == "confirmed").Sum(d => d.Amount);
    }

    // -------- Wallet Adjustments --------
    /// <summary>
    /// Adds a manual adjustment (positive or negative) to an apartment's wallet for a month.
    /// </summary>
    public WalletAdjustment AddWalletAdjustment(Building building, string aptId, decimal amount, string? reason, string monthKey, string createdBy)
    {
        ArgumentNullException.ThrowIfNull(building);
        FinanceCommandValidation.ValidateMonthKey(monthKey);
        FinanceCommandValidation.ValidateActor(createdBy, nameof(createdBy));
        if (string.IsNullOrWhiteSpace(aptId) || !building.Apartments.Any(a => a.Id == aptId))
            throw new ArgumentException("Apartment must belong to the target building.", nameof(aptId));
        if (amount == 0 || decimal.Round(amount, 2, MidpointRounding.AwayFromZero) != amount)
            throw new ArgumentOutOfRangeException(nameof(amount), "Adjustment must be non-zero and use whole currency cents.");
        if (string.IsNullOrWhiteSpace(reason))
            throw new ArgumentException("A reason is required for every wallet adjustment.", nameof(reason));

        building.WalletAdjustments ??= new List<WalletAdjustment>();
        var adj = new WalletAdjustment
        {
            Id = "adj-" + Guid.NewGuid().ToString("N"),
            AptId = aptId,
            Amount = amount,
            Reason = reason.Trim(),
            MonthKey = monthKey,
            CreatedAt = DateTime.UtcNow.ToString("o"),
            CreatedBy = createdBy.Trim()
        };
        building.WalletAdjustments.Add(adj);
        return adj;
    }

    // ============================================================
    // ✅ Helper: ترتيب موحّد للحركات
    // ============================================================
    private static List<WalletTransactionVm> OrderTransactions(List<WalletTransactionVm> txs)
    {
        return txs
            .OrderByDescending(t => t.CreatedAt)
            .ThenBy(t => t.Type == "carry_over" ? 0 :
                         t.Type == "monthly_fee_due" ? 1 :
                         t.Type == "revenue" ? 2 :
                         t.Type == "expense" ? 3 : 4)
            .ToList();
    }

    // ============================================================
    // ✅ Building-level totals
    // ============================================================
    public (decimal Collected, decimal Expenses, decimal Revenues, int OpenCount, int ClosedCount, decimal Balance, decimal TotalWallet)
        TotalsOf(Building building, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var openApts = building.Apartments.Where(a => !a.Closed).ToList();

        var collected = building.Apartments.Sum(a => TotalConfirmedDeposits(building, a.Id, monthKey));
        var expenses = m.Expenses.Sum(e => e.Amount);
        var revenues = m.Revenues.Sum(r => r.Amount);
        var totalWallet = building.Apartments.Sum(a => ComputeWalletBalance(building, a.Id, monthKey));

        return (collected, expenses, revenues, openApts.Count,
            building.Apartments.Count - openApts.Count, collected + revenues - expenses, totalWallet);
    }

    // ============================================================
    // ✅ إعادة حساب carryOver من شهر معين لحد النهاية
    // ============================================================
    /// <summary>
    /// Recomputes the carry-over of every month after the given month, so later months reflect a change made to an earlier one.
    /// </summary>
    public void RecomputeCarryOverFrom(Building building, string fromMonthKey)
    {
        if (building.Months == null) return;

        var monthsToRecompute = building.Months.Keys
            .Where(k => string.Compare(k, fromMonthKey, StringComparison.Ordinal) >= 0)
            .OrderBy(k => k)
            .ToList();

        foreach (var monthKey in monthsToRecompute)
        {
            var prevMonthKey = GetPreviousMonthKey(building, monthKey);
            var m = building.Months[monthKey];

            if (prevMonthKey != null)
            {
                m.CarryOver = ComputeCarryOverForNextMonth(building, prevMonthKey);
            }
            else
            {
                m.CarryOver = building.Apartments.ToDictionary(a => a.Id, a => 0m);
            }
        }
    }

}
