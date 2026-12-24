using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="BuildingManagementMvc.Controllers.ResidentWalletController.Index"/>
/// statement filtering and the <c>CreateDeposit</c> validation guards that must reject a
/// submission before any financial write happens.
/// </summary>
public sealed class ResidentWalletControllerCoverageS11Tests : WalletControllersCoverageS11
{
    private async Task SeedStatementAsync()
    {
        await SeedBuildingAsync();
        var periodId = await SeedPeriodAsync(CurrentMonth, coversNow: true);
        await using var db = new AppDbContext(Options);
        AddPostedEntry(db, periodId, LedgerEntryKind.Deposit, 100m);
        AddPostedEntry(db, periodId, LedgerEntryKind.MonthlyCharge, -100m);
        AddPostedEntry(db, periodId, LedgerEntryKind.ExpenseAllocation, -50m);
        AddPostedEntry(db, periodId, LedgerEntryKind.RevenueAllocation, 25m);
        AddPostedEntry(db, periodId, LedgerEntryKind.WalletAdjustment, -5m);
        AddPostedEntry(db, periodId, LedgerEntryKind.OpeningBalance, 200m);
        db.PaymentDeposits.Add(new PaymentDepositEntity
        {
            PaymentDepositId = Guid.NewGuid(), PeriodId = periodId, BuildingId = BuildingId,
            ApartmentId = ApartmentId, Amount = 40m, CurrencyCode = "EGP",
            Status = PaymentDepositStatus.Cancelled, SubmittedAtUtc = DateTime.UtcNow,
            CancelledAtUtc = DateTime.UtcNow, ResolutionReason = "duplicate"
        });
        await db.SaveChangesAsync();
    }

    private void AddPostedEntry(AppDbContext db, Guid periodId, LedgerEntryKind kind, decimal amount)
    {
        var transactionId = Guid.NewGuid();
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = transactionId, PeriodId = periodId, BuildingId = BuildingId,
            Kind = LedgerTransactionKind.MonthlyCharge, Status = LedgerTransactionStatus.Posted,
            IdempotencyKey = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow
        });
        db.LedgerEntries.Add(new LedgerEntryEntity
        {
            LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = transactionId, PeriodId = periodId,
            BuildingId = BuildingId, ApartmentId = ApartmentId, EntryKind = kind, SignedAmount = amount,
            CurrencyCode = "EGP", EffectiveAtUtc = DateTime.UtcNow, CreatedAtUtc = DateTime.UtcNow
        });
    }

    [Theory]
    [InlineData("all")]
    [InlineData("deposits")]
    [InlineData("expenses")]
    [InlineData("revenues")]
    [InlineData("carry_over")]
    [InlineData("adjustments")]
    [InlineData("monthly_fee")]
    [InlineData("success")]
    [InlineData("failed")]
    [InlineData("pending")]
    [InlineData("deposits, success")]
    public async Task Index_WithEachTypeFilter_ReturnsTheView(string typeFilter)
    {
        await SeedStatementAsync();

        var result = await CreateResidentController().Index(null, typeFilter: typeFilter);

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task Index_WithAStatusFilter_OnlyKeepsMatchingTransactions()
    {
        await SeedStatementAsync();
        var controller = CreateResidentController();

        var result = await controller.Index(null, typeFilter: null, statusFilter: "cancelled");

        Assert.IsType<ViewResult>(result);
        var transactions = Assert.IsType<PagedResult<WalletTransactionVm>>((object)controller.ViewBag.Transactions);
        Assert.NotEmpty(transactions.Items);
        Assert.All(transactions.Items, item => Assert.Equal("cancelled", item.Status));
    }

    [Fact]
    public async Task Index_ForAnAjaxRequest_ReturnsTheStatementPartial()
    {
        await SeedStatementAsync();
        var controller = CreateResidentController();
        controller.Request.Headers["X-Requested-With"] = "XMLHttpRequest";

        var result = await controller.Index(null);

        Assert.IsType<PartialViewResult>(result);
    }

    [Theory]
    [InlineData("{MONTH}", 10, 0, 0)]
    [InlineData("{MONTH}", 10, 1, 1)]
    [InlineData("{MONTH}", 0, 1, 0)]
    [InlineData("{MONTH}", 1.23456, 1, 0)]
    public async Task CreateDeposit_WithInvalidInput_RedirectsWithAnError(
        string month, decimal amount, int validCommand, int longNote)
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();

        var result = await controller.CreateDeposit(
            month.Replace("{MONTH}", CurrentMonth),
            amount,
            longNote == 1 ? new string('n', 1001) : null,
            validCommand == 1 ? Guid.NewGuid() : Guid.Empty,
            null, null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WhenTheApartmentIsMissing_ReturnsNotFound()
    {
        await SeedBuildingAsync(includeApartment: false);

        var result = await CreateResidentController().CreateDeposit(
            CurrentMonth, 10m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task CreateDeposit_WhenTheIdentityIsUnknown_RedirectsWithAnError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController(userId: Guid.NewGuid());

        var result = await controller.CreateDeposit(CurrentMonth, 10m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WhenThereIsNoOpenPeriod_RedirectsWithAnError()
    {
        await SeedBuildingAsync();
        await SeedActorAsync(buildingAdmin: false);
        var controller = CreateResidentController();

        var result = await controller.CreateDeposit("2026-12", 10m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WithAnInvalidMonth_RedirectsWithAnError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();

        var result = await controller.CreateDeposit("2026-13", 10m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WithAnOversizedReceipt_RedirectsWithAnError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();

        var result = await controller.CreateDeposit(
            CurrentMonth, 10m, null, Guid.NewGuid(),
            new FakeFormFile(new byte[4], length: 13L * 1024 * 1024), null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WithANonImageReceipt_RedirectsWithAnError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();

        var result = await controller.CreateDeposit(
            CurrentMonth, 10m, null, Guid.NewGuid(),
            new FakeFormFile("not an image"u8.ToArray()), null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WhenTheUploadFails_RedirectsWithAnError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();
        var cloudinary = new CloudinaryService(
            new ConfigurationBuilder().Build(), NullLogger<CloudinaryService>.Instance);

        var result = await controller.CreateDeposit(
            CurrentMonth, 10m, null, Guid.NewGuid(), new FakeFormFile(ValidPng()), cloudinary);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
        Assert.Null(controller.TempData["Message"]);
    }

    [Fact]
    public async Task CreateDeposit_WithARepeatedCommand_SetsTheWorkflowError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController();
        var commandId = Guid.NewGuid();

        var first = await controller.CreateDeposit(CurrentMonth, 100m, "note", commandId, null, null!);
        Assert.IsType<RedirectToActionResult>(first);
        Assert.NotNull(controller.TempData["Message"]);

        var second = await controller.CreateDeposit(CurrentMonth, 200m, "note", commandId, null, null!);

        Assert.IsType<RedirectToActionResult>(second);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task CreateDeposit_WhenTheWorkflowFails_SetsTheGenericError()
    {
        await SeedResidentBillingAsync();
        var controller = CreateResidentController(
            depositWorkflow: DepositWorkflow(new ThrowingDbContextFactory(new NotSupportedException("boom"))));

        var result = await controller.CreateDeposit(CurrentMonth, 100m, null, Guid.NewGuid(), null, null!);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private async Task SeedResidentBillingAsync()
    {
        await SeedBuildingAsync();
        await SeedActorAsync(buildingAdmin: false);
        await SeedPeriodAsync(CurrentMonth, coversNow: true);
    }
}
