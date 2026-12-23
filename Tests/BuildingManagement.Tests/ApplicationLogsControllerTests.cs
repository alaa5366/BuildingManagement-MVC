using System.Text;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the application log screen against a real temp log directory: filter
/// validation, matching, and the sanitized CSV export.
/// </summary>
public sealed class ApplicationLogsControllerTests : IDisposable
{
    private readonly string _root;
    private readonly ApplicationLogQueryService _logs;

    public ApplicationLogsControllerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-applogs-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "logs", "serilog"));
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(_root);
        _logs = new ApplicationLogQueryService(
            environment.Object, NullLogger<ApplicationLogQueryService>.Instance,
            new MemoryCache(new MemoryCacheOptions()));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    private void WriteLog(params string[] lines) =>
        File.WriteAllLines(Path.Combine(_root, "logs", "serilog", "serilog-test.txt"), lines);

    private ApplicationLogsController CreateController(string role = "superadmin")
    {        var controller = new ApplicationLogsController(_logs);
        var httpContext = new DefaultHttpContext
        {
            User = new System.Security.Claims.ClaimsPrincipal(
                new System.Security.Claims.ClaimsIdentity(
                    [new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.Role, role)],
                    "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static Task<IActionResult> IndexAsync(ApplicationLogsController controller,
        string? from = null, string? to = null, string? level = null, int? httpStatusCode = null,
        double? minDurationMs = null, double? maxDurationMs = null) =>
        controller.Index(from, to, level, null, null, null, null, null,
            httpStatusCode, minDurationMs, maxDurationMs);

    private static Task<IActionResult> ExportCsvAsync(ApplicationLogsController controller,
        int? httpStatusCode = null) =>
        controller.ExportCsv(null, null, null, null, null, null, null, null, httpStatusCode, null, null);

    [Fact]
    public async Task Index_WithAnOutOfRangeStatusCode_ShowsAValidationError()
    {
        var controller = CreateController();

        var result = await IndexAsync(controller, httpStatusCode: 99);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<ApplicationLogsViewModel>(view.Model);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Index_WithAnInvertedDurationRange_ShowsAValidationError()
    {
        var controller = CreateController();

        var result = await IndexAsync(controller, minDurationMs: 500, maxDurationMs: 100);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Index_WithAnInvertedDateRange_ShowsAValidationError()
    {
        var controller = CreateController();

        var result = await IndexAsync(controller, from: "2026-02-01", to: "2026-01-01");

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
    }

    [Fact]
    public async Task Index_ReturnsTheMatchingEntries()
    {
        WriteLog(
            "2026-12-23 10:00:00.000 +02:00 [INF] First message",
            "2026-12-23 10:00:01.000 +02:00 [ERR] Second message");
        var controller = CreateController();

        var result = await IndexAsync(controller, level: "Error");

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ApplicationLogsViewModel>(view.Model);
        var entry = Assert.Single(model.Results.Items);
        Assert.Equal("Error", entry.Level);
        Assert.Contains("Second message", entry.Message);
    }

    [Fact]
    public async Task Index_WithoutLogFiles_ReturnsAnEmptyPage()
    {
        var controller = CreateController();

        var result = await IndexAsync(controller);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<ApplicationLogsViewModel>(view.Model);
        Assert.Empty(model.Results.Items);
    }

    [Fact]
    public async Task ExportCsv_WithInvalidFilters_ReturnsBadRequest()
    {
        var result = await ExportCsvAsync(CreateController(), httpStatusCode: 999);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task ExportCsv_ReturnsTheSanitizedEntries()
    {
        WriteLog("2026-12-23 10:00:00.000 +02:00 [ERR] Login failed password=supersecret-value");
        var controller = CreateController();

        var result = await ExportCsvAsync(controller);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.StartsWith("text/csv", file.ContentType);
        var text = Encoding.UTF8.GetString(file.FileContents);
        Assert.Contains("TimestampUtc,Level,Message", text);
        Assert.Contains("Login failed", text);
        Assert.DoesNotContain("supersecret-value", text);
    }
}
