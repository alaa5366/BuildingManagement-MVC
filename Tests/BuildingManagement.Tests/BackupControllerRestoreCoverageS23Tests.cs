using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the restore workflow of BackupController end to end on an in-memory database:
/// a valid ZIP renders the preview view, a confirmed session restores rows into the result view,
/// invalid selections render the failure result, and an unreadable upload or a failing audit log
/// redirects with an error. Every preview temp file is cleaned up.
/// </summary>
public sealed class BackupControllerRestoreCoverageS23Tests : IDisposable
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly BackupService _backup;
    private readonly List<string> _tempFiles = [];

    public BackupControllerRestoreCoverageS23Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-restore-coverage-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        _backup = new BackupService(
            new TestDbContextFactory(_options), _audit.Object, NullLogger<BackupService>.Instance);
    }

    public void Dispose()
    {
        foreach (var file in _tempFiles)
        {
            try { File.Delete(file); } catch { /* best effort cleanup */ }
        }
    }

    private BackupController CreateController(string userId = "admin-1")
    {
        var controller = new BackupController(
            buildings: null!, template: null!, import: null!, backup: _backup, scheduled: null!,
            env: new Mock<IWebHostEnvironment>().Object,
            logger: NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, userId)], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<byte[]> CreateBackupAsync()
    {
        var (bytes, result) = await _backup.CreateBackupAsync(["buildings"], "admin-1");
        Assert.True(result.Success, string.Join("; ", result.Errors));
        return bytes;
    }

    private async Task<RestorePreview> PreviewAsync(BackupController controller, byte[] bytes)
    {
        var formFile = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "backupFile", "backup.zip");
        var result = await controller.PreviewRestore(formFile);
        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("RestorePreview", view.ViewName);
        var preview = Assert.IsType<RestorePreview>(view.Model);
        if (preview.TempFilePath is not null) _tempFiles.Add(preview.TempFilePath);
        return preview;
    }

    private void FailAuditLog() =>
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("audit unavailable"));

    [Fact]
    public async Task PreviewRestore_WithAValidBackup_ReturnsThePreviewView()
    {
        // A unique user keeps this restore session away from the per-user session limit.
        var userId = "preview-only-" + Guid.NewGuid().ToString("N");
        var controller = CreateController(userId);

        var preview = await PreviewAsync(controller, await CreateBackupAsync());

        Assert.True(preview.Success);
        Assert.NotNull(preview.RestoreSessionId);
        Assert.Contains(preview.Collections, item => item.Collection == "buildings");

        // Consume the session so it does not linger in the process-wide session store.
        await _backup.RestoreSessionAsync(
            preview.RestoreSessionId!, ["buildings"], overwrite: false, userId);
    }

    [Fact]
    public async Task PreviewRestore_WhenTheUploadCannotBeRead_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.PreviewRestore(new ThrowingFormFile("backup.zip"));

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExecuteRestore_WithAValidSession_RestoresTheRowsAndReturnsTheResultView()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Restore Tower", BuildingNumber = "BLD-777" });
            await db.SaveChangesAsync();
        }
        var controller = CreateController();
        var preview = await PreviewAsync(controller, await CreateBackupAsync());
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.RemoveRange(db.Buildings);
            await db.SaveChangesAsync();
        }

        var result = await controller.ExecuteRestore(
            preview.RestoreSessionId!, ["buildings"], overwrite: false);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("RestoreResult", view.ViewName);
        var restore = Assert.IsType<RestoreResult>(view.Model);
        Assert.True(restore.Success, string.Join("; ", restore.Errors));
        Assert.Equal(1, restore.Restored);
        await using var verify = new AppDbContext(_options);
        Assert.Equal("Restore Tower", (await verify.Buildings.SingleAsync()).Name);
    }

    [Fact]
    public async Task ExecuteRestore_WithAnInvalidCollection_ReturnsTheFailedResultView()
    {
        var controller = CreateController();
        var preview = await PreviewAsync(controller, await CreateBackupAsync());

        var result = await controller.ExecuteRestore(
            preview.RestoreSessionId!, ["not-a-real-collection"], overwrite: false);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("RestoreResult", view.ViewName);
        var restore = Assert.IsType<RestoreResult>(view.Model);
        Assert.False(restore.Success);
        Assert.NotEmpty(restore.Errors);
    }

    [Fact]
    public async Task ExecuteRestore_WhenTheAuditLogFails_RedirectsWithAnError()
    {
        var controller = CreateController();
        var preview = await PreviewAsync(controller, await CreateBackupAsync());
        FailAuditLog();

        var result = await controller.ExecuteRestore(
            preview.RestoreSessionId!, ["buildings"], overwrite: false);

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

    private sealed class ThrowingFormFile(string fileName) : IFormFile
    {
        public string ContentType => "application/octet-stream";
        public string ContentDisposition => $"form-data; name=\"backupFile\"; filename=\"{fileName}\"";
        public IHeaderDictionary Headers { get; } = new HeaderDictionary();
        public long Length => 10;
        public string Name => "backupFile";
        public string FileName => fileName;
        public void CopyTo(Stream target) => throw new IOException("stream unavailable");
        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default)
            => throw new IOException("stream unavailable");
        public Stream OpenReadStream() => throw new IOException("stream unavailable");
    }
}
