namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileResidentActivityDto(
    string Type, string Status, decimal Amount, string Note, string CreatedAt);

public sealed record MobileResidentHomeSummaryResponse(
    string BuildingName, string ApartmentLabel, string CurrentMonth,
    decimal Balance, decimal PaidThisMonth, decimal ExpectedMonthly, int ProgressPercent,
    decimal TotalPaidAllTime, decimal TotalExpenses, decimal TotalRevenue, int MonthsCount,
    int UnreadCount, int ActivePollsCount, int OpenMaintenanceCount,
    decimal LastDepositAmount, string LastDepositDate,
    IReadOnlyList<MobileResidentActivityDto> RecentActivity);
