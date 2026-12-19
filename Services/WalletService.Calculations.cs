using System.Text.RegularExpressions;
using BuildingManagementMvc.Models;

namespace BuildingManagementMvc.Services;

/// <summary>Balance, distribution and carry-over calculations.</summary>
public partial class WalletService
{

    // -------- Distribution --------
    /// <summary>
    /// Splits the month's expenses equally between open apartments using deterministic largest-remainder cent allocation.
    /// </summary>
    public Dictionary<string, decimal> RecalculateDistribution(Building building, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var openApts = building.Apartments.Where(a => !a.Closed).ToList();
        var totalExpenses = m.Expenses.Sum(e => e.Amount);
        var distribution = new Dictionary<string, decimal>();

        if (openApts.Count > 0)
        {
            if (totalExpenses > 0)
            {
                DistributeExactCents(totalExpenses, openApts, distribution);
            }
            else
            {
                foreach (var apt in openApts) distribution[apt.Id] = 0;
            }
        }
        else
        {
            foreach (var a in building.Apartments) distribution[a.Id] = 0;
        }

        m.Distribution = distribution;
        return distribution;
    }

    /// <summary>
    /// Splits the month's revenues equally between open apartments using deterministic largest-remainder cent allocation.
    /// </summary>
    public Dictionary<string, decimal> RecalculateRevenueDistribution(Building building, string monthKey)
    {
        var m = GetOrCreateMonth(building, monthKey);
        var openApts = building.Apartments.Where(a => !a.Closed).ToList();
        var distribution = new Dictionary<string, decimal>();

        if (openApts.Count > 0)
        {
            var totalRevenues = m.Revenues.Sum(r => r.Amount);
            if (totalRevenues > 0)
            {
                DistributeExactCents(totalRevenues, openApts, distribution);
            }
            else
            {
                foreach (var apt in openApts) distribution[apt.Id] = 0;
            }
        }
        else
        {
            foreach (var a in building.Apartments) distribution[a.Id] = 0;
        }

        m.RevenueDistribution = distribution;
        return distribution;
    }

    // -------- Balance --------
    /// <summary>
    /// Computes an apartment's wallet balance for a month: carried-over balance, plus confirmed deposits, minus the monthly fee, minus the expense share, plus the revenue share, plus manual adjustments.
    /// </summary>
    public decimal ComputeWalletBalance(Building building, string aptId, string monthKey)
    {
        var apt = building.Apartments.FirstOrDefault(a => a.Id == aptId);
        if (apt == null) return 0;
        if (!building.Months.TryGetValue(monthKey, out var m)) return 0;

        decimal balance = 0;

        if (m.CarryOver != null && m.CarryOver.TryGetValue(aptId, out var carry))
            balance += carry;

        var monthlyFee = apt.MonthlyFee;
        var totalPaid = m.Deposits
            .Where(d => d.AptId == aptId && d.Status == "confirmed")
            .Sum(d => d.Amount);

        if (!apt.Closed && monthlyFee > 0)
            balance += totalPaid - monthlyFee;
        else
            balance += totalPaid;

        if (m.Distribution.TryGetValue(aptId, out var dist))
            balance -= dist;

        if (m.RevenueDistribution.TryGetValue(aptId, out var revDist))
            balance += revDist;

        var adjustments = building.WalletAdjustments
            .Where(a => a.AptId == aptId && a.MonthKey == monthKey);
        foreach (var adj in adjustments)
            balance += adj.Amount;

        return Math.Round(balance, 2);
    }

    // ============================================================
    // ✅ حساب الرصيد المُرحّل للشهر الجديد
    // ============================================================
    /// <summary>
    /// Computes the carry over for next month.
    /// </summary>
    public Dictionary<string, decimal> ComputeCarryOverForNextMonth(
        Building building,
        string previousMonthKey)
    {
        var result = new Dictionary<string, decimal>();

        if (!building.Months.TryGetValue(previousMonthKey, out var prevMonth))
        {
            foreach (var apt in building.Apartments)
                result[apt.Id] = 0;
            return result;
        }

        foreach (var apt in building.Apartments)
        {
            var prevBalance = ComputeWalletBalance(building, apt.Id, previousMonthKey);
            result[apt.Id] = prevBalance;
        }

        return result;
    }

    // Deterministic equal allocation using the largest-remainder method.
    // Amounts are rounded to cents once; residual cents are assigned by immutable ApartmentId order.
    // This guarantees conservation and makes results independent of SQL/in-memory row ordering.
    private static void DistributeExactCents(decimal total, IReadOnlyList<Apartment> apartments,
        IDictionary<string, decimal> distribution)
    {
        if (apartments.Count == 0) return;

        var ordered = apartments
            .OrderBy(a => a.Id, StringComparer.Ordinal)
            .ToArray();
        var totalCents = decimal.ToInt64(Math.Round(total * 100m, 0, MidpointRounding.AwayFromZero));
        var baseCents = Math.DivRem(totalCents, ordered.Length, out var remainderCents);
        var residualCount = Math.Abs(remainderCents);
        var residualSign = Math.Sign(remainderCents);

        for (var i = 0; i < ordered.Length; i++)
        {
            var cents = baseCents + (i < residualCount ? residualSign : 0L);
            distribution[ordered[i].Id] = cents / 100m;
        }

        if (distribution.Values.Sum() != Math.Round(total, 2, MidpointRounding.AwayFromZero))
            throw new InvalidOperationException("Financial allocation failed to conserve the source total.");
    }
}
