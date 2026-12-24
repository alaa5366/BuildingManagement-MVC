using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the maintenance expense posting error branches in S18.
/// </summary>
public sealed class MaintenanceExpenseErrorCoverageS18Tests
{
    private readonly MaintenanceExpenseTestContextCoverageS18 _context = new();

    [Fact]
    public async Task AddToExpenses_WithNonPositiveCostOrACancelledRecord_ReportsAnError()
    {
        await _context.SeedAsync(false);
        var open = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var cancelled = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Door", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "cancelled", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(open.Id, 0m);

        Assert.NotNull(controller.TempData["Error"]);
        controller.TempData.Clear();

        await controller.AddToExpenses(cancelled.Id, 10m);

        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_WithoutAnActiveExpenseCategory_ReportsAnError()
    {
        await _context.SeedAsync(false);
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(created.Id, 10m);

        Assert.Equal("لا توجد فئة مصروفات نشطة لتسجيل تكلفة الصيانة.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_WhenTheFinancialPeriodIsMissing_ReportsTheWorkflowError()
    {
        await _context.SeedAsync(false, ("c-maint", "صيانة", true));
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(created.Id, 10m);

        Assert.Equal("The selected financial period is unavailable or closed.",
            controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_WithAnAmountThatIsNotPreciseToCents_ReportsTheValidationError()
    {
        await _context.SeedAsync(true, ("c-maint", "صيانة", true));
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(created.Id, 10.005m);

        var error = Assert.IsType<string>(controller.TempData["Error"]);
        Assert.Contains("precise to cents", error);
    }

    [Fact]
    public async Task AddToExpenses_WhenTheAuditLogFails_ReportsAGenericError()
    {
        await _context.SeedAsync(true, ("c-maint", "صيانة", true));
        _context.Audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("audit unavailable"));
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(created.Id, 10m);

        Assert.Equal("تعذر إضافة تكلفة الصيانة إلى المصروفات.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task AddToExpenses_WhenAResidentNoticeFails_StillReportsSuccess()
    {
        var oversizedName = "صيانة " + new string('ط', 4000);
        await _context.SeedAsync(true, ("c-maint", oversizedName, true));
        var created = await _context.Maintenance.AddAsync(
            MaintenanceExpenseTestContextCoverageS18.BuildingId, "Pipe", null,
            MaintenanceExpenseTestContextCoverageS18.Date, 0m, null, "open", "admin");
        var controller = _context.CreateController();

        await controller.AddToExpenses(created.Id, 50m);

        Assert.Null(controller.TempData["Error"]);
        Assert.NotNull(controller.TempData["Message"]);
        Assert.Equal(0, await _context.QueryAsync(db => db.NotificationMessages.CountAsync()));
    }
}
