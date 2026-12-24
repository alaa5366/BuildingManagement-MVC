using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  WalletController	المحفظة (أرصدة + دفعات معلقة + تعديلات)
// ============================================================
/// <summary>
/// Admin wallet management: apartment balances, confirming/cancelling/editing payments, manual adjustments and WhatsApp messages.
/// </summary>
/// <remarks>
/// Access: requires one of the roles <c>admin</c>.
/// </remarks>
[Authorize(Roles = "admin")]
[BuildingManagementMvc.Attributes.PlanFeature("wallet")]
[AdminPermission("wallet.read")]
public class WalletController : Controller
{
    private readonly TargetDepositWorkflowService _depositWorkflow;
    private readonly TargetWalletReadService _targetWallet;
    private readonly TargetAccountIdentityResolver _identityResolver;
    private readonly TargetWalletAdjustmentWorkflowService _adjustmentWorkflow;
    private readonly TargetNotificationsService _targetNotifications;
    private readonly Microsoft.Extensions.Logging.ILogger<WalletController> _logger;

    /// <summary>
    /// Initializes a new instance of the <see cref="WalletController"/> class.
    /// </summary>
    public WalletController(
        TargetDepositWorkflowService depositWorkflow,
        TargetWalletReadService targetWallet,
        TargetAccountIdentityResolver identityResolver,
        TargetWalletAdjustmentWorkflowService adjustmentWorkflow,
        TargetNotificationsService targetNotifications,
        Microsoft.Extensions.Logging.ILogger<WalletController> logger)
    {
        _depositWorkflow = depositWorkflow;
        _targetWallet = targetWallet;
        _identityResolver = identityResolver;
        _adjustmentWorkflow = adjustmentWorkflow;
        _targetNotifications = targetNotifications;
        _logger = logger;
    }

    private string BuildingId => User.FindFirstValue("buildingId")!;

    /// <summary>
    /// Shows the main page of the wallet screen.
    /// </summary>
    /// <remarks>
    /// HTTP GET.
    /// </remarks>
    [HttpGet]
    public async Task<IActionResult> Index(string? month, int page = 1, int pageSize = 50)
    {
        var building = await _targetWallet.GetBuildingShellAsync(BuildingId, null, HttpContext.RequestAborted);
        if (building == null) return NotFound();

        var mk = string.IsNullOrWhiteSpace(month)
            ? await _targetWallet.GetCurrentPeriodKeyAsync(BuildingId, cancellationToken: HttpContext.RequestAborted)
            : month;
        TargetWalletAdminSnapshot snapshot;
        try
        {
            snapshot = await _targetWallet.GetAdminSnapshotAsync(BuildingId, mk, HttpContext.RequestAborted);
        }
        catch (ArgumentException ex)
        {
            TempData["Error"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }

        // Soft-deleted floors/apartments stay in storage for restore, but are not part
        // of the active wallet view.
        var floorOrderMap = building.Floors.Where(f => !f.Deleted)
            .ToDictionary(f => f.Id, f => f.Order);
        var allBalances = building.Apartments
            .Where(a => !a.Deleted)
            .OrderBy(a => floorOrderMap.GetValueOrDefault(a.FloorId, int.MaxValue))
            .ThenBy(a => a.Number)
            .Select(a => (Apt: a, Balance: snapshot.Balances.GetValueOrDefault(a.Id)))
            .ToList();

        var pagedBalances = PagedResult<(Apartment Apt, decimal Balance)>
            .Create(allBalances, page, pageSize);

        var allPending = snapshot.PendingDeposits
            .Select(item =>
            {
                var apartment = building.Apartments.FirstOrDefault(a => a.Id == item.ApartmentId)
                    ?? new Apartment { Id = item.ApartmentId, Number = 0, Label = item.ApartmentId };
                return (apartment, item.Deposit, item.MonthKey);
            })
            .ToList();
        var pagedPending = PagedResult<(Apartment Apt, Deposit Deposit, string MonthKey)>
            .Create(allPending, 1, pageSize);

        var depositHistory = snapshot.DepositHistory
            .Select(item =>
            {
                var apartment = building.Apartments.FirstOrDefault(a => a.Id == item.ApartmentId)
                    ?? new Apartment { Id = item.ApartmentId, Number = 0, Label = item.ApartmentId };
                return (apartment, item.Deposit, item.MonthKey);
            })
            .ToList();

        var totals = snapshot.Totals;
        var openPeriod = await _targetWallet.GetSubmissionContextAsync(
            BuildingId, mk, HttpContext.RequestAborted);

        ViewBag.OpenPeriodId = openPeriod?.PeriodId;
        ViewBag.Building = building;
        ViewBag.Month = mk;
        ViewBag.Balances = pagedBalances;
        ViewBag.Pending = pagedPending;
        ViewBag.DepositHistory = depositHistory;
        ViewBag.Totals = totals;
        ViewBag.RouteValues = new Dictionary<string, string?>
        {
            ["month"] = mk,
            ["pageSize"] = pageSize.ToString()
        };

        return View();
    }

    // ============================================================
    // ✅ تأكيد دفعة
    // ============================================================
    /// <summary>
    /// Confirms the deposit.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [AdminPermission("deposit.confirm")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmDeposit(string month, string depositId)
    {
        var mk = string.IsNullOrWhiteSpace(month)
            ? await _targetWallet.GetCurrentPeriodKeyAsync(BuildingId, cancellationToken: HttpContext.RequestAborted)
            : month;
        if (!Guid.TryParse(depositId, out var paymentDepositId))
        {
            TempData["Error"] = "معرّف الدفعة غير صالح.";
            return RedirectToAction("Index", new { month = mk });
        }

        var actorAccountId = await _identityResolver.ResolveAsync(User, HttpContext.RequestAborted);
        if (actorAccountId is null)
        {
            TempData["Error"] = "تعذر تحديد حساب المسؤول في النظام المستهدف.";
            return RedirectToAction("Index", new { month = mk });
        }

        try
        {
            var pendingBefore = (await _targetWallet.GetPendingForBuildingAsync(BuildingId, HttpContext.RequestAborted))
                .FirstOrDefault(item => item.PaymentDepositId == paymentDepositId);
            var transactionId = await _depositWorkflow.ConfirmAsync(
                paymentDepositId, actorAccountId.Value,
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                HttpContext.RequestAborted);
            if (transactionId is null)
            {
                TempData["Error"] = "الدفعة غير موجودة.";
                return RedirectToAction("Index", new { month = mk });
            }

            // The target workflow owns the state transition, ledger posting and audit event.
            if (pendingBefore is not null)
                await TryCreateDepositNoticeAsync(pendingBefore.ApartmentId, "تم تأكيد الإيداع",
                    $"تم تأكيد إيداع بقيمة {pendingBefore.Amount:0.##} {pendingBefore.CurrencyCode}.");
            TempData["Message"] = Loc.T("Deposit_Confirmed_Successfully");
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception) { TempData["Error"] = "تعذر تأكيد الدفعة. لم يتم تعديل الرصيد."; }

        return RedirectToAction("Index", new { month = mk });
    }

    /// <summary>Cancels a pending deposit and records the supplied reason.</summary>
    [HttpPost]
    [AdminPermission("deposit.cancel")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelDeposit(string month, string depositId, string? reason)
    {
        var mk = string.IsNullOrWhiteSpace(month)
            ? await _targetWallet.GetCurrentPeriodKeyAsync(BuildingId, cancellationToken: HttpContext.RequestAborted)
            : month;
        if (!Guid.TryParse(depositId, out var paymentDepositId))
        {
            TempData["Error"] = "معرّف الدفعة غير صالح.";
            return RedirectToAction("Index", new { month = mk });
        }

        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["Error"] = "سبب الإلغاء مطلوب لحفظ سجل العملية.";
            return RedirectToAction("Index", new { month = mk });
        }

        var actorAccountId = await _identityResolver.ResolveAsync(User, HttpContext.RequestAborted);
        if (actorAccountId is null)
        {
            TempData["Error"] = "تعذر تحديد حساب المسؤول في النظام المستهدف.";
            return RedirectToAction("Index", new { month = mk });
        }

        try
        {
            var pendingBefore = (await _targetWallet.GetPendingForBuildingAsync(BuildingId, HttpContext.RequestAborted))
                .FirstOrDefault(item => item.PaymentDepositId == paymentDepositId);
            var cancelled = await _depositWorkflow.CancelAsync(
                paymentDepositId, actorAccountId.Value, reason,
                HttpContext.RequestAborted);
            if (cancelled && pendingBefore is not null)
                await TryCreateDepositNoticeAsync(pendingBefore.ApartmentId, "تم إلغاء الإيداع",
                    $"تم إلغاء الإيداع بقيمة {pendingBefore.Amount:0.##} {pendingBefore.CurrencyCode}. السبب: {reason.Trim()}");
            TempData[cancelled ? "Message" : "Error"] = cancelled
                ? Loc.T("Deposit_Cancelled_Successfully")
                : "الدفعة غير موجودة.";
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception) { TempData["Error"] = "تعذر إلغاء الدفعة. لم يتم تعديل الرصيد."; }

        return RedirectToAction("Index", new { month = mk });
    }

    /// <summary>Applies a wallet adjustment through the controlled adjustment workflow.</summary>
    [HttpPost]
    [AdminPermission("wallet.adjust")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddAdjustment(
        string month, string aptId, decimal amount, string? reason, Guid commandId)
    {
        var mk = string.IsNullOrWhiteSpace(month)
            ? await _targetWallet.GetCurrentPeriodKeyAsync(BuildingId, cancellationToken: HttpContext.RequestAborted)
            : month;
        var actorAccountId = await _identityResolver.ResolveAsync(User, HttpContext.RequestAborted);
        if (actorAccountId is null)
        {
            TempData["Error"] = "تعذر تحديد حساب المسؤول في النظام المستهدف.";
            return RedirectToAction("Index", new { month = mk });
        }

        try
        {
            if (commandId == Guid.Empty) commandId = Guid.NewGuid();
            await _adjustmentWorkflow.AddAsync(
                BuildingId, aptId, mk, actorAccountId.Value, amount, reason ?? "",
                commandId.ToString("D"), HttpContext.RequestAborted);
            TempData["Message"] = "تم تسجيل التسوية في دفتر الأستاذ بنجاح.";
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception) { TempData["Error"] = "تعذر تسجيل التسوية. لم يتم تعديل الرصيد."; }

        return RedirectToAction("Index", new { month = mk });
    }

    // ============================================================
    // ✅ Phase 21 — تعديل دفعة معلقة (المبلغ + الملاحظة بس)
    // ============================================================
    /// <summary>
    /// Updates the deposit.
    /// </summary>
    /// <remarks>
    /// HTTP POST.
    /// </remarks>
    [HttpPost]
    [AdminPermission("deposit.update")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDeposit(
        string month,
        string depositId,
        decimal amount,
        string? note,
        string? reason)
    {
        var mk = string.IsNullOrWhiteSpace(month)
            ? await _targetWallet.GetCurrentPeriodKeyAsync(BuildingId, cancellationToken: HttpContext.RequestAborted)
            : month;
        if (!Guid.TryParse(depositId, out var paymentDepositId))
        {
            TempData["Error"] = "معرّف الدفعة غير صالح.";
            return RedirectToAction("Index", new { month = mk });
        }
        var actorAccountId = await _identityResolver.ResolveAsync(User, HttpContext.RequestAborted);
        if (actorAccountId is null)
        {
            TempData["Error"] = "تعذر تحديد حساب المسؤول في النظام المستهدف.";
            return RedirectToAction("Index", new { month = mk });
        }

        try
        {
            var updated = await _depositWorkflow.UpdatePendingAsync(
                paymentDepositId, actorAccountId.Value, amount, note, reason ?? "",
                HttpContext.RequestAborted);
            if (updated)
            {
                var pendingAfter = (await _targetWallet.GetPendingForBuildingAsync(BuildingId, HttpContext.RequestAborted))
                    .FirstOrDefault(item => item.PaymentDepositId == paymentDepositId);
                if (pendingAfter is not null)
                    await TryCreateDepositNoticeAsync(pendingAfter.ApartmentId, "تم تعديل بيانات الإيداع",
                        $"تم تحديث مبلغ الإيداع إلى {amount:0.##} {pendingAfter.CurrencyCode}.");
            }
            TempData[updated ? "Message" : "Error"] = updated
                ? Loc.T("Payment_Updated_Successfully")
                : Loc.T("The_Payment_Does_Not_Exist");
        }
        catch (ArgumentException ex) { TempData["Error"] = ex.Message; }
        catch (InvalidOperationException ex) { TempData["Error"] = ex.Message; }
        catch (Exception) { TempData["Error"] = Loc.T("Update_Failed_2"); }

        return RedirectToAction("Index", new { month = mk });
    }

    /// <summary>Streams a wallet receipt only to an administrator scoped to the owning building.</summary>
    [HttpGet]
    public async Task<IActionResult> Receipt(Guid depositId,
        [FromServices] WalletReceiptAccessService receiptAccess)
    {
        var receipt = await receiptAccess.GetForAdminAsync(
            BuildingId, depositId, HttpContext.RequestAborted);
        if (receipt is null) return NotFound();

        Response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        Response.Headers["Content-Disposition"] = "inline";
        return File(receipt.Bytes, receipt.ContentType);
    }
    private async Task TryCreateDepositNoticeAsync(string apartmentId, string title, string body)
    {
        try
        {
            await _targetNotifications.CreateResidentDepositNoticeAsync(
                BuildingId, apartmentId, title, body, HttpContext.RequestAborted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Deposit notification failed for building {BuildingId}, apartment {ApartmentId}.",
                BuildingId, apartmentId);
        }
    }
}
