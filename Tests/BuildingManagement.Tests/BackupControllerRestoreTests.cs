using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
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
/// Covers the restore guards of BackupController: invalid uploads and unknown
/// restore sessions must redirect with an error and never touch the database.
/// </summary>
public sealed class BackupControllerRestoreTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public BackupControllerRestoreTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-restore-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        BackupFileProtector.Initialize("restore-tests-secret");
    }

    private BackupController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        var controller = new BackupController(
            buildings: null!,
            template: null!,
            import: null!,
            backup: new BackupService(factory, audit.Object, NullLogger<BackupService>.Instance),
            scheduled: null!,
            env: new Mock<Microsoft.AspNetCore.Hosting.IWebHostEnvironment>().Object,
            logger: NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static IFormFile CreateFormFile(byte[] content, string fileName) =>
        new FormFile(new MemoryStream(content), 0, content.Length, "backupFile", fileName);

    [Fact]
    public async Task PreviewRestore_WithoutAFile_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.PreviewRestore(null!);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task PreviewRestore_WithANonZipFile_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.PreviewRestore(CreateFormFile([1, 2, 3], "backup.txt"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task PreviewRestore_WithAnInvalidArchive_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.PreviewRestore(CreateFormFile([1, 2, 3, 4, 5], "backup.zip"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExecuteRestore_WithIncompleteData_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.ExecuteRestore("", [], overwrite: false);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExecuteRestore_ForAnUnknownSession_ReturnsTheFailedResultView()
    {
        var controller = CreateController();

        var result = await controller.ExecuteRestore(Guid.NewGuid().ToString("N"), ["buildings"], overwrite: false);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("RestoreResult", view.ViewName);
        var model = Assert.IsType<BuildingManagementMvc.Models.RestoreResult>(view.Model);
        Assert.False(model.Success);
        Assert.NotEmpty(model.Errors);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
