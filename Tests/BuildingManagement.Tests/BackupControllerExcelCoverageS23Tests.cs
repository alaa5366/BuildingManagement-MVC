using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using ClosedXML.Excel;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Adds coverage for the Excel import flow of BackupController: a signed template with real
/// apartment rows must render the confirmation view, an unreadable upload must redirect with an
/// error, and the ConfirmImport import paths (auto building number, reload failure, rollback
/// failure) must always clean up or report an error instead of throwing.
/// </summary>
public sealed class BackupControllerExcelCoverageS23Tests
{
    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Excel:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

    private static ExcelTemplateService CreateTemplateService() =>
        new(CreateConfiguration(), NullLogger<ExcelTemplateService>.Instance);

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-excel-coverage-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static BackupController CreateController(
        BuildingsService? buildings = null,
        ExcelImportService? importService = null,
        ExcelTemplateService? templateService = null)
    {
        var template = templateService ?? CreateTemplateService();
        var controller = new BackupController(
            buildings: buildings!,
            template: template,
            import: importService ?? new ExcelImportService(
                template, new TestDbContextFactory(CreateOptions()), NullLogger<ExcelImportService>.Instance),
            backup: null!,
            scheduled: null!,
            env: new Mock<IWebHostEnvironment>().Object,
            logger: NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "superadmin@example.test"),
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))
            ], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static BuildingsService CreateBuildingsService(
        IDbContextFactory<AppDbContext> factory) =>
        new(new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);

    private static IFormFile CreateFormFile(byte[] content, string fileName) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "excelFile", fileName);

    private static byte[] CreateFilledTemplate(ExcelTemplateService template)
    {
        using var source = new MemoryStream(template.GenerateTemplate());
        using var workbook = new XLWorkbook(source);
        var info = workbook.Worksheet("Building Info");
        info.Cell(2, 2).Value = "Coverage Tower";
        info.Cell(4, 2).Value = "123456";
        info.Cell(5, 2).Value = "01000000001";
        var apartments = workbook.Worksheet("Floors & Apartments");
        apartments.Cell(6, 1).Value = "الدور الأرضي";
        apartments.Cell(6, 4).Value = "Resident One";
        apartments.Cell(6, 5).Value = "01000000002";
        apartments.Cell(6, 6).Value = "654321";
        apartments.Cell(6, 7).Value = 150;
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static BuildingImportData CreateImportData(string buildingNumber) => new()
    {
        Name = "Imported Tower " + Guid.NewGuid().ToString("N")[..6],
        BuildingNumber = buildingNumber,
        AdminPin = "123456",
        AdminWhatsapp = "01000000011",
        Apartments =
        [
            new ApartmentImportData
            {
                FloorLabel = "Ground", FloorOrder = 0, AptNumber = 1, Owner = "Resident One",
                WhatsApp = "01000000012", Pin = "123456", MonthlyFee = 100m
            }
        ]
    };

    [Fact]
    public async Task UploadExcel_WithAValidTemplate_ReturnsTheConfirmImportView()
    {
        var template = CreateTemplateService();
        var controller = CreateController(templateService: template);

        var result = await controller.UploadExcel(
            CreateFormFile(CreateFilledTemplate(template), "import.xlsx"));

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("ConfirmImport", view.ViewName);
        var data = Assert.IsType<BuildingImportData>(view.Model);
        Assert.Equal("Coverage Tower", data.Name);
        Assert.Single(data.Apartments);
        Assert.NotNull(controller.TempData["ImportDataJson"]);
    }

    [Fact]
    public async Task UploadExcel_WhenTheUploadCannotBeRead_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.UploadExcel(new ThrowingFormFile("import.xlsx"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WithAnAutoBuildingNumber_RollsBackWhenTheAggregateSaveFails()
    {
        // The in-memory provider has no rowversion, so the second aggregate save always fails.
        // The auto-generated building number branch must run before that and still report an error.
        var options = CreateOptions();
        var factory = new TestDbContextFactory(options);
        var controller = CreateController(CreateBuildingsService(factory));
        controller.TempData["ImportDataJson"] = JsonSerializer.Serialize(CreateImportData(""));

        var result = await controller.ConfirmImport(new ExcelImportService(
            CreateTemplateService(), factory, NullLogger<ExcelImportService>.Instance));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WhenTheCreatedBuildingCannotBeReloaded_RollsBack()
    {
        var options = CreateOptions();
        var factory = new TestDbContextFactory(options);
        var buildings = new BuildingsService(
            new NullReturningBuildingStore(factory), NullLogger<BuildingsService>.Instance);
        var controller = CreateController(buildings);
        controller.TempData["ImportDataJson"] = JsonSerializer.Serialize(CreateImportData("IMP-1"));

        var result = await controller.ConfirmImport(new ExcelImportService(
            CreateTemplateService(), factory, NullLogger<ExcelImportService>.Instance));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WhenTheDatabaseFailsMidImport_StillRedirectsWithAnError()
    {
        var options = CreateOptions();
        var factory = new FailingAfterNContextCallsFactory(3, options);
        var controller = CreateController(CreateBuildingsService(factory));
        controller.TempData["ImportDataJson"] = JsonSerializer.Serialize(CreateImportData("IMP-2"));

        var result = await controller.ConfirmImport(new ExcelImportService(
            CreateTemplateService(), factory, NullLogger<ExcelImportService>.Instance));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }

    private sealed class NullReturningBuildingStore(IDbContextFactory<AppDbContext> factory)
        : BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance)
    {
        public override Task<BuildingManagementMvc.Models.Building?> GetByIdAsync(
            string id, CancellationToken ct = default)
            => Task.FromResult<BuildingManagementMvc.Models.Building?>(null);
    }

    private sealed class FailingAfterNContextCallsFactory(int succeedCalls, DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        private int _calls;

        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) > succeedCalls)
                throw new InvalidOperationException("database unavailable");
            return Task.FromResult(new AppDbContext(options));
        }
    }

    private sealed class ThrowingFormFile(string fileName) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => $"form-data; name=\"excelFile\"; filename=\"{fileName}\"";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => 10;
        public string Name => "excelFile";
        public string FileName => fileName;
        public void CopyTo(Stream target) => throw new IOException("stream unavailable");
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
            => throw new IOException("stream unavailable");
        public Stream OpenReadStream() => throw new IOException("stream unavailable");
    }
}
