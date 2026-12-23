using System.Security.Claims;
using System.Text;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the backup exports: JSON of one or all buildings and the Excel workbook.
/// The exported files must never contain stored credentials.
/// </summary>
public sealed class BackupControllerExportTests
{
    private const string BuildingId = "b1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;

    public BackupControllerExportTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-export-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
    }

    private BackupController CreateController()
    {
        var controller = new BackupController(
            buildings: _buildings,
            template: null!,
            import: null!,
            backup: null!,
            scheduled: null!,
            env: new Mock<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().Object,
            logger: NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "superadmin@example.test")], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId,
            Name = "Export Tower",
            BuildingNumber = "EXP-1",
            AdminPin = "999999",
            AdminWhatsapp = "+201000000001",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments =
            [
                new Apartment
                {
                    Id = "a1", FloorId = "f1", Number = 1, Owner = "Owner One",
                    Phone = "01000000001", Pin = "123456", MonthlyFee = 100m, Notes = "note"
                }
            ],
            ExpenseCategories = [new FinancialCategory { Id = "ec1", Name = "Repair", Color = "#111111", Active = true }],
            RevenueCategories = [new FinancialCategory { Id = "rc1", Name = "Donation", Color = "#222222", Active = true }]
        });
    }

    [Fact]
    public async Task ExportJson_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController().ExportJson("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ExportJson_ReturnsTheBuildingWithoutCredentials()
    {
        await SeedBuildingAsync();

        var result = await CreateController().ExportJson(BuildingId);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/json", file.ContentType);
        var json = Encoding.UTF8.GetString(file.FileContents);
        Assert.Contains("Export Tower", json);
        Assert.DoesNotContain("123456", json);
        Assert.DoesNotContain("999999", json);
    }

    [Fact]
    public async Task ExportAllJson_ReturnsEveryBuildingSummary()
    {
        await SeedBuildingAsync();

        var result = await CreateController().ExportAllJson();

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/json", file.ContentType);
        var json = Encoding.UTF8.GetString(file.FileContents);
        Assert.Contains("Export Tower", json);
        Assert.Contains("\"count\": 1", json);
    }

    [Fact]
    public async Task ExportExcel_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController().ExportExcel("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ExportExcel_ReturnsTheWorkbookWithEmptyPinColumns()
    {
        await SeedBuildingAsync();

        var result = await CreateController().ExportExcel(BuildingId);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        using var stream = new MemoryStream(file.FileContents);
        using var workbook = new XLWorkbook(stream);
        Assert.True(workbook.Worksheets.Contains("Building Info"));
        Assert.True(workbook.Worksheets.Contains("Floors & Apartments"));
        Assert.True(workbook.Worksheets.Contains("Expense Categories"));
        Assert.True(workbook.Worksheets.Contains("Revenue Categories"));
        Assert.Equal("", workbook.Worksheet("Building Info").Cell(4, 2).GetString());
        Assert.Equal("", workbook.Worksheet("Floors & Apartments").Cell(2, 6).GetString());
        Assert.Equal("Owner One", workbook.Worksheet("Floors & Apartments").Cell(2, 4).GetString());
        Assert.Equal("Repair", workbook.Worksheet("Expense Categories").Cell(2, 1).GetString());
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
