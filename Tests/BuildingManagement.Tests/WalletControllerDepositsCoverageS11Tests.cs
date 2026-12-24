using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the deposit lifecycle actions on
/// <see cref="BuildingManagementMvc.Controllers.WalletController"/>: confirming,
/// cancelling and editing pending deposits, including their guard and error paths.
/// </summary>
public sealed class WalletControllerDepositsCoverageS11Tests : WalletControllersCoverageS11
{
    [Fact]
    public async Task Index_WithAnInvalidMonth_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController();

        var result = await controller.Index("2026-13");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    [InlineData("update")]
    public async Task DepositActions_WithAnInvalidDepositId_RedirectWithAnError(string action)
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController();

        IActionResult result = action switch
        {
            "confirm" => await controller.ConfirmDeposit("2026-12", "not-a-guid"),
            "cancel" => await controller.CancelDeposit("2026-12", "not-a-guid", "reason"),
            _ => await controller.UpdateDeposit("2026-12", "not-a-guid", 10m, null, "reason")
        };

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CancelDeposit_WithoutAReason_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController();

        var result = await controller.CancelDeposit("2026-12", Guid.NewGuid().ToString("D"), "  ");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WhenTheIdentityIsUnknown_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController(userId: Guid.NewGuid());

        var result = await controller.ConfirmDeposit("2026-12", Guid.NewGuid().ToString("D"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WithAnEmptyDepositId_SetsTheWorkflowArgumentError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.ConfirmDeposit("2026-12", Guid.Empty.ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.StartsWith("Deposit id is required.", (string)controller.TempData["Error"]!);
    }

    [Fact]
    public async Task ConfirmDeposit_WhenTheDepositIsMissing_SetsTheNotFoundError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.ConfirmDeposit("2026-12", Guid.NewGuid().ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Message"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WhenTheDepositIsNotPending_SetsTheInvalidOperationError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var periodId = await SeedPeriodAsync("2026-12");
        var depositId = await SeedDepositAsync(periodId, status: PaymentDepositStatus.Cancelled);
        var controller = CreateWalletController();

        var result = await controller.ConfirmDeposit("2026-12", depositId.ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Only a pending deposit can be confirmed.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WhenTheWorkflowFails_SetsTheGenericError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController(
            wallet: Wallet(new ThrowingDbContextFactory(new NotSupportedException("boom"))));

        var result = await controller.ConfirmDeposit("2026-12", Guid.NewGuid().ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("تعذر تأكيد الدفعة. لم يتم تعديل الرصيد.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmDeposit_WhenItSucceeds_CreatesAResidentNotice()
    {
        var depositId = await SeedPendingDepositViaWorkflowAsync();
        var controller = CreateWalletController();

        var result = await controller.ConfirmDeposit(CurrentMonth, depositId.ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(Options);
        Assert.True(await db.NotificationMessages.AnyAsync(message => message.Title == "تم تأكيد الإيداع"));
    }

    [Fact]
    public async Task ConfirmDeposit_WhenTheNoticeFails_StillReportsSuccess()
    {
        var depositId = await SeedPendingDepositViaWorkflowAsync();
        var controller = CreateWalletController(
            notifications: new TargetNotificationsService(
                new ThrowingDbContextFactory(new NotSupportedException("no-notifications"))));

        var result = await controller.ConfirmDeposit(CurrentMonth, depositId.ToString("D"));

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task CancelDeposit_WhenTheIdentityIsUnknown_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController(userId: Guid.NewGuid());

        var result = await controller.CancelDeposit("2026-12", Guid.NewGuid().ToString("D"), "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CancelDeposit_WithAnEmptyDepositId_SetsTheWorkflowArgumentError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.CancelDeposit("2026-12", Guid.Empty.ToString("D"), "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.StartsWith("Deposit id is required.", (string)controller.TempData["Error"]!);
    }

    [Fact]
    public async Task CancelDeposit_WhenTheDepositIsMissing_SetsTheNotFoundError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.CancelDeposit("2026-12", Guid.NewGuid().ToString("D"), "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Message"]);
    }

    [Fact]
    public async Task CancelDeposit_WhenTheDepositIsNotPending_SetsTheInvalidOperationError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var periodId = await SeedPeriodAsync("2026-12");
        var depositId = await SeedDepositAsync(periodId, status: PaymentDepositStatus.Confirmed);
        var controller = CreateWalletController();

        var result = await controller.CancelDeposit("2026-12", depositId.ToString("D"), "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Only a pending deposit can be cancelled.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task CancelDeposit_WhenItSucceeds_CreatesAResidentNotice()
    {
        var depositId = await SeedPendingDepositViaWorkflowAsync();
        var controller = CreateWalletController();

        var result = await controller.CancelDeposit(CurrentMonth, depositId.ToString("D"), "duplicate payment");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(Options);
        Assert.True(await db.NotificationMessages.AnyAsync(message => message.Title == "تم إلغاء الإيداع"));
    }

    [Fact]
    public async Task CancelDeposit_WhenTheWorkflowFails_SetsTheGenericError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController(
            depositWorkflow: DepositWorkflow(new ThrowingDbContextFactory(new NotSupportedException("boom"))));

        var result = await controller.CancelDeposit("2026-12", Guid.NewGuid().ToString("D"), "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("تعذر إلغاء الدفعة. لم يتم تعديل الرصيد.", controller.TempData["Error"]);
    }
}
