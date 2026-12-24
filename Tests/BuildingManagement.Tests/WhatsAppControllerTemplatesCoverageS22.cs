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
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the <c>Index</c>, <c>SaveTemplate</c> and <c>DeleteTemplate</c> actions of
/// <see cref="WhatsAppController"/>, including the impersonation guard, TempData messages and
/// the service exception handling.
/// </summary>
public sealed class WhatsAppControllerTemplatesCoverageS22
{
    private const string BuildingId = "building-1";

    [Fact]
    public async Task Index_ForAnExistingBuilding_ReturnsThePageWithTheTemplateCatalog()
    {
        var options = CreateOptions();
        await SeedBuildingAsync(options);
        var controller = CreateController(options);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<WhatsAppIndexViewModel>(view.Model);
        Assert.Equal("Tower", model.BuildingName);
        Assert.Single(model.Apartments);
        object? catalog = controller.ViewBag.Templates;
        var templates = Assert.IsType<Dictionary<string, (string Name, string Text)>>(catalog);
        Assert.Same(WhatsAppTemplateService.Templates, templates);
    }

    [Fact]
    public async Task Index_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController(CreateOptions()).Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task SaveTemplate_WhenImpersonated_IsForbidden()
    {
        var options = CreateOptions();
        var controller = CreateController(options, impersonated: true);

        Assert.IsType<ForbidResult>(await controller.SaveTemplate("Name", "Body", null));

        await using var db = new AppDbContext(options);
        Assert.Empty(db.SavedWhatsAppTemplates);
    }

    [Fact]
    public async Task SaveTemplate_WithValidInput_StoresTheTemplateAndRedirects()
    {
        var options = CreateOptions();
        var controller = CreateController(options);

        var result = await controller.SaveTemplate("Payment", "Hello", null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(WhatsAppController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(options);
        var entity = await db.SavedWhatsAppTemplates.SingleAsync();
        Assert.Equal("Payment", entity.Name);
        Assert.Equal("Hello", entity.Message);
    }

    [Fact]
    public async Task SaveTemplate_WithInvalidInput_ShowsTheValidationMessage()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.SaveTemplate("a", "Body", null);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("اسم القالب يجب أن يكون بين حرفين و100 حرف.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task SaveTemplate_ForAnUnknownTemplateId_ShowsTheMissingTemplateMessage()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.SaveTemplate("Name", "Body", Guid.NewGuid());

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("القالب المطلوب غير موجود.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task DeleteTemplate_WhenImpersonated_IsForbidden()
    {
        var result = await CreateController(CreateOptions(), impersonated: true).DeleteTemplate(Guid.NewGuid());

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DeleteTemplate_ForAnExistingTemplate_ReportsSuccess()
    {
        var options = CreateOptions();
        var templateId = Guid.NewGuid();
        await using (var seed = new AppDbContext(options))
        {
            seed.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = templateId,
                BuildingId = BuildingId,
                Name = "Name",
                Message = "Message"
            });
            await seed.SaveChangesAsync();
        }
        var controller = CreateController(options);

        var result = await controller.DeleteTemplate(templateId);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
        await using var db = new AppDbContext(options);
        Assert.False((await db.SavedWhatsAppTemplates.SingleAsync()).IsActive);
    }

    [Fact]
    public async Task DeleteTemplate_ForAMissingTemplate_ReportsError()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.DeleteTemplate(Guid.NewGuid());

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("القالب غير موجود.", controller.TempData["Error"]);
    }

    private static async Task SeedBuildingAsync(DbContextOptions<AppDbContext> options)
    {
        await using var db = new AppDbContext(options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, BuildingNumber = "BLD-1", Name = "Tower" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId,
            Id = "apt-1",
            FloorId = "floor-1",
            Number = 1,
            Owner = "Owner",
            Phone = "01001234567"
        });
        await db.SaveChangesAsync();
    }

    private static WhatsAppController CreateController(
        DbContextOptions<AppDbContext> options,
        bool impersonated = false,
        Mock<IAuditLogger>? audit = null)
    {
        var factory = new TestDbContextFactory(options);
        var controller = new WhatsAppController(
            new TargetWhatsAppService(factory),
            new TargetNotificationsService(factory),
            (audit ?? new Mock<IAuditLogger>()).Object);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, "admin-1"),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId)
        };
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        httpContext.Request.Scheme = "https";
        httpContext.Request.Host = new HostString("example.com");
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
