using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class LanguageManagementControllerTests : IDisposable
{
    private readonly string _root;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly LanguageAdministrationService _service;

    public LanguageManagementControllerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-language-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        _service = new LanguageAdministrationService(new TestDbContextFactory(_options),
            Mock.Of<IAuditLogger>(), NullLogger<LanguageAdministrationService>.Instance);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    [Fact]
    public async Task Index_ForAnImpersonatedSession_IsForbidden()
    {
        var result = await CreateController(impersonated: true).Index(null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsTheAdministrationPage()
    {
        var result = await CreateController().Index(null, null, null, missingOnly: true);

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotNull(view.Model);
    }

    [Fact]
    public async Task ScanSources_RequiresANonImpersonatedActor()
    {
        Assert.IsType<ForbidResult>(await CreateController(impersonated: true)
            .ScanSources(CancellationToken.None));
        Assert.IsType<ForbidResult>(await CreateController(includeActor: false)
            .ScanSources(CancellationToken.None));
    }

    [Fact]
    public async Task ScanSources_ScansTheContentRootAndRedirects()
    {
        await File.WriteAllTextAsync(Path.Combine(_root, "Sample.cs"),
            "class Sample { string Text => Loc.T(\"Hello_World\"); }");
        var controller = CreateController();

        var result = await controller.ScanSources(CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task ExportExcel_ForAnImpersonatedSession_IsForbidden()
    {
        var result = await CreateController(impersonated: true).ExportExcel(CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task ExportExcel_ReturnsTheWorkbook()
    {
        var result = await CreateController().ExportExcel(CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", file.ContentType);
        Assert.Equal("translations-template.xlsx", file.FileDownloadName);
        Assert.NotEmpty(file.FileContents);
    }

    [Fact]
    public async Task PreviewExcel_WithoutAFile_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.PreviewExcel(null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ImportExcel_ValidatesTheActorAndTheFile()
    {
        Assert.IsType<ForbidResult>(await CreateController(impersonated: true)
            .ImportExcel(null, null, CancellationToken.None));
        Assert.IsType<ForbidResult>(await CreateController(includeActor: false)
            .ImportExcel(null, null, CancellationToken.None));

        var controller = CreateController();
        var result = await controller.ImportExcel(null, null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ExportCsv_ForAnImpersonatedSession_IsForbidden()
    {
        var result = await CreateController(impersonated: true).ExportCsv(CancellationToken.None);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task ExportCsv_ReturnsACsvFileWithABom()
    {
        var result = await CreateController().ExportCsv(CancellationToken.None);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.StartsWith("text/csv", file.ContentType);
        Assert.Equal("translations.csv", file.FileDownloadName);
        Assert.True(file.FileContents.Length >= 3);
        Assert.Equal([0xEF, 0xBB, 0xBF], file.FileContents[..3]);
    }

    [Fact]
    public async Task ImportCsv_WithoutAFile_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.ImportCsv(null, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ImportCsv_WithAnInvalidHeader_RedirectsWithAnError()
    {
        var controller = CreateController();
        var file = CreateFormFile("Wrong,Header\n1,2");

        var result = await controller.ImportCsv(file, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ImportCsv_WithAValidFile_ImportsAndRedirects()
    {
        await using (var db = new AppDbContext(_options))
        {
            db.Languages.Add(new LanguageEntity
            {
                CultureCode = "ar", EnglishName = "Arabic", NativeName = "العربية",
                Direction = "rtl", IsEnabled = true, IsDefault = true
            });
            await db.SaveChangesAsync();
        }
        var controller = CreateController();
        var file = CreateFormFile(
            "Key,Category,SourceGroup,Description,Culture,Value\r\nHello_World,Shared,Shared,,ar,Hello\r\n");

        var result = await controller.ImportCsv(file, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task SaveLanguage_WithAnInvalidCulture_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.SaveLanguage(
            "not-a-culture", "English", "English", "LTR", null, null, true, false, 0, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task SaveTranslation_WithAnInvalidPayload_RedirectsWithAnError()
    {
        var controller = CreateController();

        var result = await controller.SaveTranslation(
            "", "Shared", "Shared", null, "ar", "value", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(LanguageManagementController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private static IFormFile CreateFormFile(string content)
    {
        var bytes = System.Text.Encoding.UTF8.GetBytes(content);
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "file", "translations.csv");
    }

    private LanguageManagementController CreateController(
        bool impersonated = false, bool includeActor = true)
    {
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.ContentRootPath).Returns(_root);
        env.SetupGet(item => item.WebRootPath).Returns(_root);
        var controller = new LanguageManagementController(_service, env.Object);
        var claims = new List<Claim> { new(ClaimTypes.Role, "superadmin") };
        if (includeActor) claims.Add(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")));
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
