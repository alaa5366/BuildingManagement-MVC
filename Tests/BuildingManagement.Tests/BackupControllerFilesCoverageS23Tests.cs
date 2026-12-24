using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the backup file management actions of BackupController against a real
/// ScheduledBackupService backed by an in-memory database and a temporary backups folder:
/// downloading an existing or missing archive and deleting a file (success and failure).
/// </summary>
public sealed class BackupControllerFilesCoverageS23Tests : IDisposable
{
    private readonly string _root;
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly ScheduledBackupService _scheduled;

    public BackupControllerFilesCoverageS23Tests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-backup-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-files-" + Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(item => item.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AppDbContext(options));
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        var backup = new BackupService(factory.Object, _audit.Object, NullLogger<BackupService>.Instance);
        _scheduled = new ScheduledBackupService(
            factory.Object, backup, _audit.Object, NullLogger<ScheduledBackupService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    private BackupController CreateController()
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.WebRootPath).Returns(Path.Combine(_root, "wwwroot"));
        env.SetupGet(item => item.ContentRootPath).Returns(_root);
        var controller = new BackupController(
            buildings: null!, template: null!, import: null!, backup: null!, scheduled: _scheduled,
            env: env.Object, logger: NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "admin-1")], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private string CreateBackupsFolder()
    {
        var folder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(folder);
        return folder;
    }

    [Fact]
    public async Task DownloadBackup_ForAMissingFile_ReturnsNotFound()
    {
        var controller = CreateController();

        Assert.IsType<NotFoundResult>(await controller.DownloadBackup("missing.zip"));
    }

    [Fact]
    public async Task DownloadBackup_ReturnsTheStoredFile()
    {
        byte[] content = [10, 20, 30];
        await File.WriteAllBytesAsync(
            Path.Combine(CreateBackupsFolder(), "scheduled-download.zip"), content);

        var result = await CreateController().DownloadBackup("scheduled-download.zip");

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal(content, file.FileContents);
        Assert.Equal("scheduled-download.zip", file.FileDownloadName);
        Assert.Equal("application/zip", file.ContentType);
    }

    [Fact]
    public async Task DeleteBackup_RemovesTheFileAndRedirects()
    {
        var path = Path.Combine(CreateBackupsFolder(), "scheduled-delete.zip");
        await File.WriteAllBytesAsync(path, [1]);
        var controller = CreateController();

        var result = await controller.DeleteBackup("scheduled-delete.zip");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.False(File.Exists(path));
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task DeleteBackup_WhenTheServiceFails_RedirectsWithAnError()
    {
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("audit unavailable"));
        var controller = CreateController();

        var result = await controller.DeleteBackup("anything.zip");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }
}
