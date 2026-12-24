using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="BuildingManagementMvc.Controllers.WalletController.AddAdjustment"/>:
/// identity resolution, workflow validation errors, the unexpected-failure guard and the
/// successful ledger posting.
/// </summary>
public sealed class WalletControllerAdjustmentsCoverageS11Tests : WalletControllersCoverageS11
{
    [Fact]
    public async Task AddAdjustment_WhenTheIdentityIsUnknown_RedirectsWithAnError()
    {
        var controller = CreateWalletController(userId: Guid.NewGuid());

        var result = await controller.AddAdjustment("2026-12", ApartmentId, -25m, "reason", Guid.NewGuid());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Theory]
    [InlineData("", -25, "reason")]
    [InlineData("apt-1", 0, "reason")]
    [InlineData("apt-1", -25, " ")]
    public async Task AddAdjustment_WithInvalidInput_SetsTheWorkflowArgumentError(
        string apartmentId, decimal amount, string reason)
    {
        await SeedActorAsync();
        var controller = CreateWalletController();

        var result = await controller.AddAdjustment("2026-12", apartmentId, amount, reason, Guid.NewGuid());

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Message"]);
    }

    [Fact]
    public async Task AddAdjustment_WhenThePeriodIsClosed_SetsTheInvalidOperationError()
    {
        await SeedActorAsync();
        await SeedPeriodAsync("2026-12", FinancialPeriodStatus.Closed);
        var controller = CreateWalletController();

        var result = await controller.AddAdjustment("2026-12", ApartmentId, -25m, "reason", Guid.NewGuid());

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("The selected financial period is closed or unavailable.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddAdjustment_WhenTheWorkflowFails_SetsTheGenericError()
    {
        await SeedActorAsync();
        var controller = CreateWalletController(
            adjustment: AdjustmentWorkflow(new ThrowingDbContextFactory(new NotSupportedException("boom"))));

        var result = await controller.AddAdjustment("2026-12", ApartmentId, -25m, "reason", Guid.NewGuid());

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("تعذر تسجيل التسوية. لم يتم تعديل الرصيد.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddAdjustment_WithoutAMonthAndCommandId_PostsTheAdjustment()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        await SeedPeriodAsync(CurrentMonth, coversNow: true);
        await SeedBuildingSettingsAsync();
        var controller = CreateWalletController();

        var result = await controller.AddAdjustment(month: "", ApartmentId, -25m, "correcting duplicate charge", Guid.Empty);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(Options);
        var transaction = await db.LedgerTransactions.SingleAsync(
            item => item.Kind == LedgerTransactionKind.WalletAdjustment);
        Assert.Equal(LedgerTransactionStatus.Posted, transaction.Status);
        var entry = await db.LedgerEntries.SingleAsync();
        Assert.Equal(-25m, entry.SignedAmount);
        Assert.Equal(ApartmentId, entry.ApartmentId);
    }
}
