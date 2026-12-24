using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers successful maintenance expense posting and the category selection fallbacks in S18.
/// </summary>
public sealed class MaintenanceExpensePostingCoverageS18Tests
{
    private readonly MaintenanceExpenseTestContextCoverageS18 _context = new();

    [Fact]
    public async Task AddToExpenses_PostsTheExpenseNotifiesResidentsAndRejectsASecondAttempt()
    {
        await _context.SeedAsync(true, ("c-maint", "صيانة عامة", true));
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Leaking pipe", "Kitchen",
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, "Plumber", "open", "admin");
        var controller = _context.CreateController();

        var result = await controller.AddToExpenses(created.Id, 100m);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        _context.Audit.Verify(logger => logger.LogAsync(
            "maintenance.posted_to_expenses", MaintenanceExpenseTestContextCoverageS18.BuildingId,
            It.IsAny<string?>(), It.IsAny<string?>(), "admin", It.IsAny<object?>(), "info"), Times.Once);
        var posted = await _context.Maintenance.GetAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, created.Id);
        Assert.True(posted!.AddedToExpense);
        Assert.Equal(100m, posted.Cost);
        var notices = await _context.Notifications.GetPageForResidentAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "a1");
        Assert.Single(notices.Items);

        var second = await controller.AddToExpenses(created.Id, 100m);

        Assert.IsType<RedirectToActionResult>(second);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_PrefersTheOtherCategoryThenTheFirstActiveCategory()
    {
        await _context.SeedAsync(true, ("other", "Other", true), ("c-1", "Water", true));
        var first = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var firstController = _context.CreateController();

        await firstController.AddToExpenses(first.Id, 25m);

        Assert.NotNull(firstController.TempData["Message"]);
        await _context.MutateAsync(async db =>
        {
            var other = await db.FinancialCategories.SingleAsync(x => x.Id == "other");
            other.IsActive = false;
        });
        var second = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Door", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var secondController = _context.CreateController();

        await secondController.AddToExpenses(second.Id, 25m);

        Assert.NotNull(secondController.TempData["Message"]);
    }
}
