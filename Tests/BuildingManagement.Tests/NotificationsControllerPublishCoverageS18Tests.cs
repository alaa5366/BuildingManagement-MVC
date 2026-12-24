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
/// Covers the WhatsApp notification publishing workflow and its failure branches in S18.
/// </summary>
public sealed class NotificationsControllerPublishCoverageS18Tests
{
    private const string BuildingId = "b1";
    private const string ApartmentId = "a1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetNotificationsService _notifications;
    private readonly TargetWhatsAppService _whatsApp;
    private readonly Mock<IAuditLogger> _audit = new();

    public NotificationsControllerPublishCoverageS18Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new TestDbContextFactoryCoverageS18(_options);
        _notifications = new TargetNotificationsService(factory);
        _whatsApp = new TargetWhatsAppService(factory);
        _audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Publish_CreatesTheDraftNotificationAndAudits()
    {
        await SeedOperationalDataAsync();

        var result = await CreateController().Publish(ApartmentId, "  Hello  ", "  World  ");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("~/Views/WhatsApp/Result.cshtml", view.ViewName);
        var model = Assert.IsType<WhatsAppResultViewModel>(view.Model);
        Assert.Contains("رسالة عامة", model.TemplateName);
        Assert.Contains("World", model.Message);
        Assert.Contains("Tower", model.Message);
        Assert.False(string.IsNullOrWhiteSpace(model.Link));
        _audit.Verify(logger => logger.LogAsync(
            "notification.whatsapp_draft_created", BuildingId, ApartmentId,
            It.IsAny<string?>(), "admin", It.IsAny<object?>(), "info"), Times.Once);
        var page = await _notifications.GetPageForResidentAsync(BuildingId, ApartmentId);
        var notice = Assert.Single(page.Items);
        Assert.Equal("Hello", notice.Title);
        Assert.Equal("World", notice.Body);
    }

    [Fact]
    public async Task Publish_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Publish(ApartmentId, "Title", "Body");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Publish_WhenWhatsAppIsDisabled_RedirectsToComposeWithAnError()
    {
        await SeedOperationalDataAsync();
        await using (var db = new AppDbContext(_options))
        {
            db.GlobalApplicationSettings.Add(new GlobalApplicationSettingsEntity
            {
                SettingsId = "global", EnableWhatsApp = false
            });
            await db.SaveChangesAsync();
        }
        var controller = CreateController();

        var result = await controller.Publish(ApartmentId, "Title", "Body");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Compose), redirect.ActionName);
        Assert.Equal("خدمة WhatsApp معطلة من إعدادات النظام.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Publish_WhenTheApartmentPhoneIsInvalid_RedirectsToComposeWithAnError()
    {
        await SeedOperationalDataAsync(phone: "123");
        var controller = CreateController();

        var result = await controller.Publish(ApartmentId, "Title", "Body");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Compose), redirect.ActionName);
        Assert.Equal("رقم هاتف الشقة غير صالح لإنشاء رابط WhatsApp.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Publish_WhenTheNotificationScopeIsInvalid_RedirectsToComposeWithAnError()
    {
        var longApartmentId = new string('x', 65);
        await SeedOperationalDataAsync(apartmentId: longApartmentId);
        var controller = CreateController();

        var result = await controller.Publish(longApartmentId, "Title", "Body");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Compose), redirect.ActionName);
        var error = Assert.IsType<string>(controller.TempData["Error"]);
        Assert.Contains("apartment scope", error);
    }

    private async Task SeedOperationalDataAsync(
        string apartmentId = ApartmentId, string phone = "01012345678")
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = apartmentId, Number = 1,
            Phone = phone, Owner = "Owner", FloorId = "f1"
        });
        await db.SaveChangesAsync();
    }

    private NotificationsController CreateController()
    {
        var controller = new NotificationsController(_notifications, _whatsApp, _audit.Object);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new(ClaimTypes.Name, "admin"),
            new("buildingId", BuildingId)
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private sealed class TestDbContextFactoryCoverageS18(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
