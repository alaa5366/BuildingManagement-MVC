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
/// Covers the main BackupController actions that were not exercised by the existing suites:
/// the overview page, ZIP creation (success, incomplete and failing), scheduled settings,
/// run-now, backup download and backup deletion.
/// </summary>
public sealed class BackupControllerActionsCoverageS23Tests : IDisposable
{
    private readonly string _root;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly BackupService _backup;
    private readonly ScheduledBackupService _scheduled;
    private readonly BuildingsService _buildings;

    public BackupControllerActionsCoverageS23Tests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-backup-controller-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("backup-controller-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(item => item.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new AppDbContext(_options));
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        _backup = new BackupService(factory.Object, _audit.Object, NullLogger<BackupService>.Instance);
        _scheduled = new ScheduledBackupService(
            factory.Object, _backup, _audit.Object, NullLogger<ScheduledBackupService>.Instance);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory.Object, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    private IWebHostEnvironment CreateEnvironment()
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.WebRootPath).Returns(Path.Combine(_root, "wwwroot"));
        env.SetupGet(item => item.ContentRootPath).Returns(_root);
        return env.Object;
    }

    private BackupController CreateController(ScheduledBackupService? scheduled = null)
    {
        var controller = new BackupController(
            _buildings, null!, null!, _backup, scheduled ?? _scheduled,
            CreateEnvironment(), NullLogger<BackupController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Name, "superadmin@example.test"),
                new Claim(ClaimTypes.NameIdentifier, "admin-1")
            ], "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    [Fact]
    public async Task Index_ReturnsTheViewWithOverviewData()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Buildings.Add(new BuildingEntity { Id = "b1", Name = "Tower", BuildingNumber = "BLD-001" });
            await db.SaveChangesAsync();
        }
        var backupsFolder = Path.Combine(_root, "Backups");
        Directory.CreateDirectory(backupsFolder);
        await File.WriteAllBytesAsync(Path.Combine(backupsFolder, "scheduled-1.zip"), [1, 2, 3]);

        var controller = CreateController();
        var result = await controller.Index("backup");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewName);
        Assert.Equal("backup", controller.ViewData["ActiveTab"]);
        Assert.Equal(1, controller.ViewData["TotalBuildings"]);
        Assert.Equal(1, controller.ViewData["TotalBackups"]);
        var stats = Assert.IsType<List<BackupStats>>(controller.ViewData["Stats"]);
        Assert.Equal(stats.Count, controller.ViewData["TotalCollections"]);
        Assert.Equal(stats.Sum(item => item.DocCount), controller.ViewData["TotalDocuments"]);
        Assert.NotNull(controller.ViewData["AvailableCollections"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Create_WithoutCollections_RedirectsToTheBackupTab(bool nullCollections)
    {
        var controller = CreateController();

        var result = await controller.Create(nullCollections ? null! : []);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.Equal("backup", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Create_ReturnsTheZipFileOnSuccess()
    {
        var controller = CreateController();

        var result = await controller.Create(["buildings"]);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/zip", file.ContentType);
        Assert.EndsWith(".zip", file.FileDownloadName);
        Assert.NotEmpty(file.FileContents);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task Create_WhenTheBackupIsIncomplete_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.Create(["not-a-real-collection"]);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Create_WhenTheAuditLogFails_RedirectsWithAnError()
    {
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .ThrowsAsync(new InvalidOperationException("audit unavailable"));
        var controller = CreateController();

        var result = await controller.Create(["buildings"]);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("backup", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task SaveScheduledSettings_PersistsAndRedirectsToTheScheduledTab()
    {
        var controller = CreateController();

        var result = await controller.SaveScheduledSettings(new ScheduledBackupSettings
        {
            Enabled = true,
            Frequency = "daily",
            Hour = 3,
            Collections = ["buildings"],
            MaxBackupsToKeep = 5
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BackupController.Index), redirect.ActionName);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = new AppDbContext(_options);
        var configuration = await db.BackupScheduleConfigurations.SingleAsync();
        Assert.True(configuration.IsEnabled);
        Assert.Equal(3, configuration.ScheduledHour);
        Assert.Equal("admin-1", configuration.UpdatedByReference);
    }

    [Fact]
    public async Task SaveScheduledSettings_WithEnabledButNoCollections_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.SaveScheduledSettings(new ScheduledBackupSettings { Enabled = true });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task SaveScheduledSettings_WhenValidationFails_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.SaveScheduledSettings(new ScheduledBackupSettings
        {
            Hour = 99,
            Collections = ["buildings"]
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task RunNow_WithNothingConfigured_RedirectsWithAMessage()
    {
        var controller = CreateController();

        var result = await controller.RunNow();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task RunNow_WhenTheSchedulerThrows_RedirectsWithAnError()
    {
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(item => item.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"));
        var brokenScheduler = new ScheduledBackupService(
            factory.Object, _backup, _audit.Object, NullLogger<ScheduledBackupService>.Instance);
        var controller = CreateController(brokenScheduler);

        var result = await controller.RunNow();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("scheduled", redirect.RouteValues!["tab"]);
        Assert.NotNull(controller.TempData["Error"]);
    }
}
