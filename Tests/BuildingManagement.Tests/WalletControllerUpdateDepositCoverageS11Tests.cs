using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="BuildingManagementMvc.Controllers.WalletController.UpdateDeposit"/>:
/// identity resolution, workflow validation errors and the resident deposit notice.
/// </summary>
public sealed class WalletControllerUpdateDepositCoverageS11Tests : WalletControllersCoverageS11
{
    [Fact]
    public async Task UpdateDeposit_WhenTheIdentityIsUnknown_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        var controller = CreateWalletController(userId: Guid.NewGuid());

        var result = await controller.UpdateDeposit("2026-12", Guid.NewGuid().ToString("D"), 10m, null, "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task UpdateDeposit_WithAnEmptyDepositId_SetsTheWorkflowArgumentError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.UpdateDeposit("2026-12", Guid.Empty.ToString("D"), 10m, null, "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.StartsWith("Deposit id is required.", (string)controller.TempData["Error"]!);
    }

    [Fact]
    public async Task UpdateDeposit_WhenTheDepositIsMissing_SetsTheNotFoundError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.UpdateDeposit("2026-12", Guid.NewGuid().ToString("D"), 10m, null, "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Message"]);
    }

    [Fact]
    public async Task UpdateDeposit_WhenTheDepositIsNotPending_SetsTheInvalidOperationError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var periodId = await SeedPeriodAsync("2026-12");
        var depositId = await SeedDepositAsync(periodId, status: PaymentDepositStatus.Cancelled);
        var controller = CreateWalletController();

        var result = await controller.UpdateDeposit("2026-12", depositId.ToString("D"), 150m, null, "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Only a pending deposit can be edited.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task UpdateDeposit_WhenItSucceeds_CreatesAResidentNotice()
    {
        var depositId = await SeedPendingDepositViaWorkflowAsync();
        var controller = CreateWalletController();

        var result = await controller.UpdateDeposit(CurrentMonth, depositId.ToString("D"), 150m, "corrected", "typo");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(Options);
        Assert.True(await db.NotificationMessages.AnyAsync(message => message.Title == "تم تعديل بيانات الإيداع"));
    }

    [Fact]
    public async Task UpdateDeposit_WhenTheApartmentIsMissing_SkipsTheNotice()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var periodId = await SeedPeriodAsync(CurrentMonth, coversNow: true);
        var depositId = await SeedDepositAsync(periodId, apartmentId: "ghost-apt");
        var controller = CreateWalletController();

        var result = await controller.UpdateDeposit(CurrentMonth, depositId.ToString("D"), 150m, null, "typo");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(Options);
        Assert.False(await db.NotificationMessages.AnyAsync());
    }

    [Fact]
    public async Task UpdateDeposit_WhenTheWorkflowFails_SetsTheGenericError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var controller = CreateWalletController(
            depositWorkflow: DepositWorkflow(new ThrowingDbContextFactory(new NotSupportedException("boom"))));

        var result = await controller.UpdateDeposit("2026-12", Guid.NewGuid().ToString("D"), 150m, null, "reason");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }
}
