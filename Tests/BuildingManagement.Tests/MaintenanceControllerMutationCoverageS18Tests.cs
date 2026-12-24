using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers maintenance update and delete outcomes, including the generic failure branches, in S18.
/// </summary>
public sealed class MaintenanceControllerMutationCoverageS18Tests
{
    private const string BuildingId = "b1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetMaintenanceService _maintenance;
    private readonly Mock<IAuditLogger> _audit = new();

    public MaintenanceControllerMutationCoverageS18Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        _maintenance = new TargetMaintenanceService(new TestDbContextFactoryCoverageS18(_options));
        _audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Update_UpdatesTheRecordAndAudits()
    {
        var created = await CreateRecordAsync();
        var controller = CreateController();

        var result = await controller.Update(
            created.Id, "New title", "New description", "2026-12-03", 0m, "Vendor", "done");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(MaintenanceController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        _audit.Verify(logger => logger.LogAsync("maintenance.updated", BuildingId,
            It.IsAny<string?>(), It.IsAny<string?>(), "admin", It.IsAny<object?>(), "info"), Times.Once);
        var updated = await _maintenance.GetAsync(BuildingId, created.Id);
        Assert.Equal("New title", updated!.Title);
        Assert.Equal("done", updated.Status);
        Assert.Equal("Vendor", updated.Vendor);
    }

    [Fact]
    public async Task Update_WhenTheRecordHasAPostedLedgerLink_ReportsAnError()
    {
        var created = await CreateRecordAsync();
        await SeedPostedExpenseAsync(created.Id);
        var controller = CreateController();

        var result = await controller.Update(
            created.Id, "New title", null, "2026-12-03", 0m, null, "done");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("A maintenance request linked to a posted ledger transaction cannot be changed.",
            controller.TempData["Error"]);
    }

    [Fact]
    public async Task Delete_WhenTheRecordHasAPostedLedgerLink_ReportsAnError()
    {
        var created = await CreateRecordAsync();
        await SeedPostedExpenseAsync(created.Id);
        var controller = CreateController();

        var result = await controller.Delete(created.Id);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("A maintenance request linked to a posted ledger transaction cannot be deleted.",
            controller.TempData["Error"]);
        Assert.NotNull(await _maintenance.GetAsync(BuildingId, created.Id));
    }

    [Fact]
    public async Task Delete_WhenTheAuditLogFails_ReportsAGenericError()
    {
        var created = await CreateRecordAsync();
        _audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("audit unavailable"));
        var controller = CreateController();

        await controller.Delete(created.Id);

        Assert.Equal("تعذر حذف سجل الصيانة.", controller.TempData["Error"]);
        Assert.Null(await _maintenance.GetAsync(BuildingId, created.Id));
    }

    [Fact]
    public async Task Add_WhenTheAuditLogFails_ReportsAGenericError()
    {
        _audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("audit unavailable"));
        var controller = CreateController();

        var result = await controller.Add("Broken door", null, "2026-12-01", null, "open");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("تعذر حفظ سجل الصيانة.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Add_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateController(buildingId: null)
            .Add("Title", null, "2026-12-01", null, "open");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Update_WhenTheAuditLogFails_ReportsAGenericError()
    {
        var created = await CreateRecordAsync();
        _audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("audit unavailable"));
        var controller = CreateController();

        await controller.Update(created.Id, "New title", null, "2026-12-03", 0m, null, "done");

        Assert.Equal("تعذر تحديث سجل الصيانة.", controller.TempData["Error"]);
    }

    private Task<MaintenanceRecord> CreateRecordAsync() =>
        _maintenance.AddAsync(BuildingId, "Fix door", null, "2026-12-02", 0m, null, "open", "admin");

    private async Task SeedPostedExpenseAsync(string maintenanceId)
    {
        var requestId = Guid.Parse(maintenanceId["mnt-".Length..]);
        await using var db = new AppDbContext(_options);
        db.LedgerTransactions.Add(new LedgerTransactionEntity
        {
            LedgerTransactionId = Guid.NewGuid(), PeriodId = Guid.NewGuid(), BuildingId = BuildingId,
            Kind = LedgerTransactionKind.Expense, Status = LedgerTransactionStatus.Posted,
            IdempotencyKey = Guid.NewGuid().ToString("N"), SourceSystem = "application",
            SourceType = "Expense", SourceKey = requestId.ToString("D"),
            CreatedAtUtc = DateTime.UtcNow, PostedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private MaintenanceController CreateController(string? buildingId = BuildingId)
    {
        var controller = new MaintenanceController(
            _maintenance, targetFinance: null!, financeWorkflow: null!,
            identityResolver: null!, notifications: null!,
            audit: _audit.Object, logger: NullLogger<MaintenanceController>.Instance);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new(ClaimTypes.Name, "admin")
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private sealed class TestDbContextFactoryCoverageS18(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
