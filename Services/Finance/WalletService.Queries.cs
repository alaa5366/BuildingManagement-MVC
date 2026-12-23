using System.Text.RegularExpressions;
using BuildingManagementMvc.Models;

namespace BuildingManagementMvc.Services;

/// <summary>Wallet and period read queries.</summary>
public partial class WalletService
{
    // -------- Month access (ensureMonth) --------
    /// <summary>
    /// Gets the data of a month for a building, creating it (with carry-over) when needed.
    /// </summary>
    public MonthData GetOrCreateMonth(Building building, string monthKey)
    {
        return EnsureMonth(building, monthKey);
    }

    /// <summary>
    /// Gets the apartment deposits.
    /// </summary>
    public List<Deposit> GetApartmentDeposits(Building building, string aptId, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        return m.Deposits.Where(d => d.AptId == aptId)
            .OrderByDescending(d => d.CreatedAt).ToList();
    }

    /// <summary>
    /// Gets all pending deposits.
    /// </summary>
    public List<(Apartment Apt, Deposit Deposit)> GetAllPendingDeposits(Building building, string monthKey)
    {
        if (!building.Months.TryGetValue(monthKey, out var m)) return new();
        var list = new List<(Apartment, Deposit)>();
        foreach (var d in m.Deposits.Where(d => d.Status == "pending"))
        {
            var apt = building.Apartments.FirstOrDefault(a => a.Id == d.AptId);
            if (apt != null) list.Add((apt, d));
        }
        return list;
    }

    /// <summary>
    /// Gets the apartment adjustments.
    /// </summary>
    public List<WalletAdjustment> GetApartmentAdjustments(Building building, string aptId) =>
        building.WalletAdjustments.Where(a => a.AptId == aptId).OrderByDescending(a => a.CreatedAt).ToList();

    // ============================================================
    // ✅ Unified transactions (لكشف حساب الشقة — شهر واحد)
    // ============================================================
    /// <summary>
    /// Gets the unified transactions.
    /// </summary>
    public List<WalletTransactionVm> GetUnifiedTransactions(Building building, string aptId, string monthKey)
    {
        var txs = new List<WalletTransactionVm>();
        if (!building.Months.TryGetValue(monthKey, out var m)) return txs;

        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        var monthlyFee = apt?.MonthlyFee ?? 0;
        var now = DateTime.UtcNow.ToString("o");

        // ✅ 1. الرصيد السابق
        if (m.CarryOver != null && m.CarryOver.TryGetValue(aptId, out var carry) && carry != 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "carry_over",
                Status = "confirmed",
                Id = "carry-" + monthKey,
                Amount = carry,
                Note = Loc.T("Previous_Balance"),
                CreatedAt = now
            });
        }

        // ✅ 2. الرسم الشهري
        if (apt != null && !apt.Closed && monthlyFee > 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "monthly_fee_due",
                Status = "confirmed",
                Id = "fee-" + monthKey,
                Amount = -monthlyFee,
                Note = Loc.T("Monthly_Fee_Due"),
                CreatedAt = now
            });
        }

        // ✅ 3. نصيب الإيرادات
        if (m.RevenueDistribution.TryGetValue(aptId, out var revDist) && revDist > 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "revenue",
                Status = "confirmed",
                Id = "revenue-" + monthKey,
                Amount = revDist,
                Note = Loc.T("Your_Share_Of_The_Building_S"),
                CreatedAt = now
            });
        }

        // ✅ 4. نصيب المصاريف
        if (m.Distribution.TryGetValue(aptId, out var dist) && dist > 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "expense",
                Status = "confirmed",
                Id = "expense-" + monthKey,
                Amount = -dist,
                Note = Loc.T("Your_Share_Of_This_Month_S"),
                CreatedAt = now
            });
        }

        // ✅ 5. الدفعات (تاريخها الفعلي)
        foreach (var d in m.Deposits.Where(d => d.AptId == aptId))
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "deposit",
                Status = d.Status,
                Id = d.Id,
                Number = d.Number,
                Amount = d.Amount,
                Note = d.Note,
                CreatedAt = d.CreatedAt,
                ReceiptUrl = d.Receipt?.Success == true ? d.Receipt.Url : null
            });
        }

        // ✅ 6. التسويات
        foreach (var adj in building.WalletAdjustments.Where(a => a.AptId == aptId && a.MonthKey == monthKey))
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "adjustment",
                Status = "confirmed",
                Id = adj.Id,
                Amount = adj.Amount,
                Note = adj.Reason,
                CreatedAt = adj.CreatedAt
            });
        }

        return OrderTransactions(txs);
    }

    // ============================================================
    // ✅ جميع الحركات لكل الشهور
    //
    // ⚠️ ملاحظة: الرسم الشهري، الإيرادات، المصروفات، الرصيد السابق
    //    تُحسب **للشهر الأحدث فقط** (لأن السابق يُلخّص في "الرصيد السابق").
    //    الدفعات والتسويات تُعرض لكل الشهور (تواريخها الفعلية).
    // ============================================================
    /// <summary>
    /// Gets all transactions.
    /// </summary>
    public List<WalletTransactionVm> GetAllTransactions(
        Building building,
        string aptId,
        string? fromMonth = null,
        string? toMonth = null,
        string? typeFilter = null,
        string? statusFilter = null)
    {
        var txs = new List<WalletTransactionVm>();
        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        if (apt == null) return txs;

        var selectedTypes = (typeFilter ?? "all")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(t => t.Trim().ToLowerInvariant())
            .ToList();
        var isAll = selectedTypes.Contains("all") || selectedTypes.Count == 0;

        var currentMonth = CurrentMonthKey();
        var now = DateTime.UtcNow.ToString("o");

        // ✅ قائمة الشهور (مرتبة تنازليًا — الأحدث أولًا)
        var allMonths = building.Months.Keys
            .Where(k => string.Compare(k, currentMonth, StringComparison.Ordinal) <= 0)
            .Where(k => string.IsNullOrWhiteSpace(fromMonth) ||
                        string.Compare(k, fromMonth, StringComparison.Ordinal) >= 0)
            .Where(k => string.IsNullOrWhiteSpace(toMonth) ||
                        string.Compare(k, toMonth, StringComparison.Ordinal) <= 0)
            .OrderByDescending(k => k)
            .ToList();

        // ✅ آخر شهر (الأحدث) — للحركات الدورية
        var latestMonthKey = allMonths.FirstOrDefault();
        if (string.IsNullOrEmpty(latestMonthKey)) return txs;

        var latestMonth = building.Months[latestMonthKey];
        var monthlyFee = apt.MonthlyFee;

        // ✅ 1. الرصيد السابق (carry_over) — مرة واحدة فقط
        if ((isAll || selectedTypes.Contains("carry_over")) &&
            latestMonth.CarryOver != null &&
            latestMonth.CarryOver.TryGetValue(aptId, out var carry) &&
            carry != 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "carry_over",
                Status = "confirmed",
                Id = "carry-" + latestMonthKey,
                Amount = carry,
                Note = Loc.T("Previous_Balance"),
                CreatedAt = now
            });
        }

        // ✅ 2. الدفعات — كل الشهور (تواريخها الحقيقية)
        foreach (var monthKey in allMonths)
        {
            if (!building.Months.TryGetValue(monthKey, out var m)) continue;

            foreach (var d in m.Deposits.Where(d => d.AptId == aptId))
            {
                bool typeMatch = isAll || selectedTypes.Contains("deposits");
                bool statusMatch = true;

                if (!isAll)
                {
                    var hasStatusFilter = selectedTypes.Contains("success")
                                       || selectedTypes.Contains("failed")
                                       || selectedTypes.Contains("pending");
                    if (hasStatusFilter)
                    {
                        statusMatch =
                            (selectedTypes.Contains("success") && d.Status == "confirmed") ||
                            (selectedTypes.Contains("failed") && d.Status == "cancelled") ||
                            (selectedTypes.Contains("pending") && d.Status == "pending");
                    }
                }

                if (typeMatch && statusMatch)
                {
                    txs.Add(new WalletTransactionVm
                    {
                        Type = "deposit",
                        Status = d.Status,
                        Id = d.Id,
                        Number = d.Number,
                        Amount = d.Amount,
                        Note = d.Note,
                        CreatedAt = d.CreatedAt,
                        ReceiptUrl = d.Receipt?.Success == true ? d.Receipt.Url : null
                    });
                }
            }
        }

        // ✅ 3. الرسم الشهري — الشهر الحالي فقط
        if (!apt.Closed && monthlyFee > 0 &&
            (isAll || selectedTypes.Contains("monthly_fee")))
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "monthly_fee_due",
                Status = "confirmed",
                Id = "fee-" + latestMonthKey,
                Amount = -monthlyFee,
                Note = Loc.T("Monthly_Fee_Due"),
                CreatedAt = now
            });
        }

        // ✅ 4. المصاريف — الشهر الحالي فقط
        if ((isAll || selectedTypes.Contains("expenses")) &&
            latestMonth.Distribution.TryGetValue(aptId, out var dist) && dist > 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "expense",
                Status = "confirmed",
                Id = "expense-" + latestMonthKey,
                Amount = -dist,
                Note = Loc.T("Your_Share_Of_This_Month_S"),
                CreatedAt = now
            });
        }

        // ✅ 5. الإيرادات — الشهر الحالي فقط
        if ((isAll || selectedTypes.Contains("revenues")) &&
            latestMonth.RevenueDistribution.TryGetValue(aptId, out var revDist) && revDist > 0)
        {
            txs.Add(new WalletTransactionVm
            {
                Type = "revenue",
                Status = "confirmed",
                Id = "revenue-" + latestMonthKey,
                Amount = revDist,
                Note = Loc.T("Your_Share_Of_The_Building_S"),
                CreatedAt = now
            });
        }

        // ✅ 6. التسويات — كل الشهور (تواريخها الحقيقية)
        foreach (var monthKey in allMonths)
        {
            if (!building.Months.TryGetValue(monthKey, out var m)) continue;

            foreach (var adj in building.WalletAdjustments.Where(a => a.AptId == aptId && a.MonthKey == monthKey))
            {
                if (!isAll && !selectedTypes.Contains("adjustments")) continue;

                txs.Add(new WalletTransactionVm
                {
                    Type = "adjustment",
                    Status = "confirmed",
                    Id = adj.Id,
                    Amount = adj.Amount,
                    Note = adj.Reason,
                    CreatedAt = adj.CreatedAt
                });
            }
        }

        return OrderTransactions(txs);
    }

    // ============================================================
    // ✅ كل الدفعات المعلقة من كل الشهور
    // ============================================================
    /// <summary>
    /// Gets all pending deposits cross month.
    /// </summary>
    public List<(Apartment Apt, Deposit Deposit, string MonthKey)> GetAllPendingDepositsCrossMonth(
        Building building)
    {
        var list = new List<(Apartment Apt, Deposit Deposit, string MonthKey)>();

        if (building.Months == null) return list;

        foreach (var kv in building.Months.OrderByDescending(x => x.Key))
        {
            var monthKey = kv.Key;
            var m = kv.Value;

            foreach (var d in m.Deposits.Where(d => d.Status == "pending"))
            {
                var apt = building.Apartments.FirstOrDefault(a => a.Id == d.AptId);
                if (apt != null)
                    list.Add((apt, d, monthKey));
            }
        }

        return list
            .OrderByDescending(x => x.Deposit.CreatedAt)
            .ToList();
    }

    // ============================================================
    // ✅ Helper: جلب آخر شهر موجود قبل الشهر الحالي
    // ============================================================
    private string? GetPreviousMonthKey(Building building, string currentMonthKey)
    {
        if (string.IsNullOrWhiteSpace(currentMonthKey)) return null;

        string? previousKey = null;
        foreach (var key in building.Months.Keys)
        {
            if (string.Compare(key, currentMonthKey, StringComparison.Ordinal) < 0)
            {
                if (previousKey == null || string.Compare(key, previousKey, StringComparison.Ordinal) > 0)
                    previousKey = key;
            }
        }

        return previousKey;
    }
}
