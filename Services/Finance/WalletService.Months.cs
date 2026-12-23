using System.Text.RegularExpressions;
using BuildingManagementMvc.Models;

namespace BuildingManagementMvc.Services;

/// <summary>Monthly wallet provisioning.</summary>
public partial class WalletService
{

    /// <summary>
    /// Returns the data of a month, creating it first when it does not exist yet. A new month starts with each apartment's balance carried over from the previous month.
    /// </summary>
    public MonthData EnsureMonth(Building building, string monthKey)
    {
        building.Months ??= new Dictionary<string, MonthData>();

        if (building.Months.TryGetValue(monthKey, out var existing))
        {
            // ✅ لو carryOver فاضي، احسبه
            if (existing.CarryOver == null || existing.CarryOver.Count == 0)
            {
                var prevKey = GetPreviousMonthKey(building, monthKey);
                if (prevKey != null)
                {
                    existing.CarryOver = ComputeCarryOverForNextMonth(building, prevKey);
                }
                else
                {
                    existing.CarryOver = new Dictionary<string, decimal>();
                    foreach (var apt in building.Apartments)
                        existing.CarryOver[apt.Id] = 0;
                }
            }

            return existing;
        }

        // ✅ شهر جديد
        var newMonth = new MonthData();
        var previousKey = GetPreviousMonthKey(building, monthKey);

        if (previousKey != null)
        {
            newMonth.CarryOver = ComputeCarryOverForNextMonth(building, previousKey);
        }
        else
        {
            foreach (var apt in building.Apartments)
                newMonth.CarryOver[apt.Id] = 0;
        }

        building.Months[monthKey] = newMonth;
        return newMonth;
    }
}
