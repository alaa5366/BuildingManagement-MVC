using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the Excel template/import operations of BackupController: the template must be a
/// real xlsx download, and every rejected upload must redirect back to the import tab
/// with an error instead of throwing.
/// </summary>
public sealed class BackupControllerExcelTests
{
    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Excel:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

    private static BackupController CreateController(ExcelTemplateService? templateService = null)
    {
        var template = templateService ?? new ExcelTemplateService(CreateConfiguration(), NullLogger<ExcelTemplateService>.Instance);
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-excel-" + Guid.NewGuid().ToString("N"))
            .Options;
        var controller = new BackupController(
            buildings: null!,
            template: template,
            import: new ExcelImportService(template, new TestDbContextFactory(options), NullLogger<ExcelImportService>.Instance),
            backup: null!,
            scheduled: null!,
            env: new Mock<IWebHostEnvironment>().Object,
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

    private static IFormFile CreateFormFile(byte[] content, string fileName)
    {
        var stream = new MemoryStream(content);
        return new FormFile(stream, 0, content.Length, "excelFile", fileName);
    }

    [Fact]
    public void DownloadTemplate_ReturnsAnXlsxFile()
    {
        var controller = CreateController();

        var result = controller.DownloadTemplate();

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        Assert.EndsWith(".xlsx", file.FileDownloadName);
        Assert.NotEmpty(file.FileContents);
    }

    [Fact]
    public async Task UploadExcel_WithoutAFile_RedirectsToTheImportTab()
    {
        var controller = CreateController();

        var result = await controller.UploadExcel(null!);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task UploadExcel_WithANonXlsxFile_RedirectsToTheImportTab()
    {
        var controller = CreateController();

        var result = await controller.UploadExcel(CreateFormFile([1, 2, 3], "import.csv"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task UploadExcel_WithAnInvalidWorkbook_RedirectsToTheImportTab()
    {
        var controller = CreateController();

        var result = await controller.UploadExcel(CreateFormFile([1, 2, 3], "import.xlsx"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task UploadExcel_WithAnEmptyGeneratedTemplate_RedirectsToTheImportTab()
    {
        var templateService = new ExcelTemplateService(CreateConfiguration(), NullLogger<ExcelTemplateService>.Instance);
        var controller = CreateController(templateService);

        var result = await controller.UploadExcel(CreateFormFile(templateService.GenerateTemplate(), "template.xlsx"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WithoutPendingData_RedirectsToTheImportTab()
    {
        var controller = CreateController();

        var result = await controller.ConfirmImport(new ExcelImportService(
            new ExcelTemplateService(CreateConfiguration(), NullLogger<ExcelTemplateService>.Instance),
            new TestDbContextFactory(new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase("backup-excel-confirm-" + Guid.NewGuid().ToString("N")).Options),
            NullLogger<ExcelImportService>.Instance));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WithCorruptedPendingData_RedirectsToTheImportTab()
    {
        var controller = CreateController();
        controller.TempData["ImportDataJson"] = "{not valid json";

        var result = await controller.ConfirmImport(null!);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ConfirmImport_WithNoApartments_RedirectsToTheImportTab()
    {
        var controller = CreateController();
        controller.TempData["ImportDataJson"] = System.Text.Json.JsonSerializer.Serialize(
            new BuildingImportData { Name = "Tower", Apartments = [] });

        var result = await controller.ConfirmImport(null!);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
