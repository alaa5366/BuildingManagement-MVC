﻿using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  ResidentHomeController	لوحة تحكم الساكن (Dashboard)
// ============================================================
/// <summary>
/// Resident dashboard: current balance, payment progress, recent activity and quick links.
/// </summary>
/// <remarks>
/// Access: requires one of the roles <c>resident</c>.
/// </remarks>
[Authorize(Roles = "resident")]
public class ResidentHomeController : Controller
{
    private readonly TargetWalletReadService _targetWallet;
    private readonly TargetPollsService _targetPolls;
    private readonly TargetMaintenanceService _targetMaintenance;
    private readonly TargetNotificationsService _targetNotifications;
    private readonly TenantFeatureEntitlementService _featureEntitlements;

    /// <summary>
    /// Initializes a new instance of the <see cref="ResidentHomeController"/> class.
    /// </summary>
    public ResidentHomeController(
        TargetWalletReadService targetWallet,
        TargetPollsService targetPolls,
        TargetMaintenanceService targetMaintenance,
        TargetNotificationsService targetNotifications,
        TenantFeatureEntitlementService featureEntitlements)
    {
        _targetWallet = targetWallet;
        _targetPolls = targetPolls;
        _targetMaintenance = targetMaintenance;
        _targetNotifications = targetNotifications;
        _featureEntitlements = featureEntitlements;
    }

    /// <summary>
    /// Shows the main page of the resident home screen.
    /// </summary>
    public async Task<IActionResult> Index()
    {
        var buildingId = User.FindFirstValue("buildingId");
        var aptId = User.FindFirstValue("apartmentId");

        var building = string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(aptId)
            ? null
            : await _targetWallet.GetBuildingShellAsync(
                buildingId, aptId, HttpContext.RequestAborted);
        var apt = building?.Apartments.SingleOrDefault(apartment => apartment.Id == aptId);

        ViewBag.Building = building;

        if (building == null || apt == null)
        {
            ViewBag.HasData = false;
            return View((Apartment?)null);
        }

        ViewBag.HasData = true;

        var features = await _featureEntitlements.GetEnabledFeaturesForPrincipalAsync(User, HttpContext.RequestAborted);
        bool HasFeature(string key) => features is null || features.Contains(key);
        var hasWallet = HasFeature("wallet");
        var hasPolls = HasFeature("polls");
        var hasNotifications = HasFeature("notifications");
        var hasMaintenance = HasFeature("maintenance");
        ViewBag.HasWalletFeature = hasWallet;
        ViewBag.HasPollsFeature = hasPolls;
        ViewBag.HasNotificationsFeature = hasNotifications;
        ViewBag.HasMaintenanceFeature = hasMaintenance;
        ViewBag.HasInvoicesFeature = HasFeature("invoices");
        ViewBag.HasDvrFeature = HasFeature("dvr_cctv");
        var currentMonth = hasWallet
            ? await _targetWallet.GetCurrentPeriodKeyAsync(building.Id, cancellationToken: HttpContext.RequestAborted)
            : DateTime.UtcNow.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);

        // ============================================================
        // 1. المالية
        // ============================================================
        var walletSnapshot = hasWallet
            ? await _targetWallet.GetApartmentAsync(building.Id, apt.Id, null, currentMonth, cancellationToken: HttpContext.RequestAborted)
            : new TargetWalletSnapshot(0m, Array.Empty<WalletTransactionVm>(), Array.Empty<Deposit>());
        var monthWalletSnapshot = hasWallet
            ? await _targetWallet.GetApartmentAsync(building.Id, apt.Id, currentMonth, currentMonth, cancellationToken: HttpContext.RequestAborted)
            : new TargetWalletSnapshot(0m, Array.Empty<WalletTransactionVm>(), Array.Empty<Deposit>());
        var balance = walletSnapshot.Balance;

        // ============================================================
        // 2. كل الحركات (لحساب الإحصائيات)
        // ============================================================
        var allTx = walletSnapshot.Transactions.ToList();
        var currentMonthTx = monthWalletSnapshot.Transactions.ToList();

        // ============================================================
        // 3. الإحصائيات â€” مدفوع الشهر ده فقط
        // ============================================================
        var paidThisMonth = currentMonthTx
            .Where(t => t.Type == "deposit" && t.Status == "confirmed")
            .Sum(t => t.Amount);

        var totalPaidAllTime = allTx
            .Where(t => t.Type == "deposit" && t.Status == "confirmed")
            .Sum(t => t.Amount);

        var totalExpenses = -allTx
            .Where(t => t.Type == "expense")
            .Sum(t => t.Amount);

        var totalRevenue = allTx
            .Where(t => t.Type == "revenue")
            .Sum(t => t.Amount);

        var monthsCount = hasWallet ? await _targetWallet.GetFinancialPeriodCountAsync(building.Id, HttpContext.RequestAborted) : 0;

        // ============================================================
        // 4. آخر 5 حركات (بدون carry_over)
        // ============================================================
        var timelineTx = allTx
            .Where(t => t.Type != "carry_over")
            .OrderByDescending(t => t.CreatedAt)
            .Take(5)
            .ToList();

        // ============================================================
        // 5. الدفعات المعلقة (آخر 3)
        // ============================================================
        var pendingDeposits = hasWallet ? (await _targetWallet.GetPendingForBuildingAsync(
                building.Id, HttpContext.RequestAborted))
            .Where(item => item.ApartmentId == apt.Id && item.PeriodKey == currentMonth)
            .OrderByDescending(item => item.SubmittedAtUtc)
            .Take(3)
            .Select(item => new Deposit
            {
                Id = item.PaymentDepositId.ToString("D"),
                Number = item.PaymentDepositId.ToString("N")[..8].ToUpperInvariant(),
                AptId = item.ApartmentId,
                Amount = item.Amount,
                Note = item.Note,
                Receipt = item.Receipt,
                Status = "pending",
                CreatedAt = item.SubmittedAtUtc.ToString("O"),
                CreatedBy = ""
            })
            .ToList() : new List<Deposit>();

        // ============================================================
        // 6. التصويتات النشطة (آخر 3)
        // ============================================================
        var activePolls = hasPolls
            ? (await _targetPolls.GetPageAsync(building.Id, 1, 3, activeOnly: true, HttpContext.RequestAborted)).Items
            : new List<Poll>();

        // ============================================================
        // 7. آخر 3 إشعارات + unread
        // ============================================================
        var allNotifications = hasNotifications
            ? await _targetNotifications.GetForResidentAsync(building.Id, apt.Id, 100, HttpContext.RequestAborted)
            : new List<Notification>();
        var notifications = allNotifications.Take(3).ToList();
        var unreadCount = hasNotifications
            ? await _targetNotifications.GetUnreadCountForResidentAsync(building.Id, apt.Id, HttpContext.RequestAborted)
            : 0;

        // ============================================================
        // 8. آخر 3 صيانة
        // ============================================================
        var maintenance = hasMaintenance
            ? (await _targetMaintenance.GetResidentLogAsync(building.Id, HttpContext.RequestAborted)).Take(3).ToList()
            : new List<MaintenanceRecord>();

        // ============================================================
        // 9. آخر دفعة (للـ Hero) â€” الشهر الحالي فقط
        // ============================================================
        var lastConfirmedDeposit = currentMonthTx
            .Where(t => t.Type == "deposit" && t.Status == "confirmed")
            .OrderByDescending(t => t.CreatedAt)
            .FirstOrDefault();

        // ============================================================
        // 10. Progress Bar
        // ============================================================
        var expectedMonthly = apt.MonthlyFee;

        var progressPercent = expectedMonthly > 0
            ? Math.Min(100, (int)Math.Round((paidThisMonth / expectedMonthly) * 100))
            : 0;

        // ============================================================
        // 11. أقدم إشعار غير مقروء
        // ============================================================
        var oldestUnread = allNotifications
            .Where(notification => !notification.Read)
            .OrderBy(notification => notification.Ts, StringComparer.Ordinal)
            .FirstOrDefault();

        var unreadDays = 0;
        if (oldestUnread != null && DateTime.TryParse(oldestUnread.Ts, out var dtUnread))
        {
            unreadDays = (int)(DateTime.UtcNow - dtUnread.ToUniversalTime()).TotalDays;
        }

        // ============================================================
        // ViewBag
        // ============================================================
        ViewBag.CurrentMonth = currentMonth;
        ViewBag.Balance = balance;

        // Stats
        ViewBag.PaidThisMonth = paidThisMonth;
        ViewBag.TotalPaidAllTime = totalPaidAllTime;
        ViewBag.TotalExpenses = totalExpenses;
        ViewBag.TotalRevenue = totalRevenue;
        ViewBag.MonthsCount = monthsCount;

        // Lists
        ViewBag.TimelineTransactions = timelineTx;
        ViewBag.PendingDeposits = pendingDeposits;
        ViewBag.ActivePolls = activePolls;
        ViewBag.Notifications = notifications;
        ViewBag.UnreadCount = unreadCount;
        ViewBag.Maintenance = maintenance;

        // Hero
        ViewBag.LastDepositAmount = lastConfirmedDeposit?.Amount ?? 0;
        ViewBag.LastDepositDate = lastConfirmedDeposit?.CreatedAt ?? "";

        // Progress
        ViewBag.ExpectedMonthly = expectedMonthly;
        ViewBag.ProgressPercent = progressPercent;

        // Action Center
        ViewBag.UnreadDays = unreadDays;

        return View(apt);
    }


}
