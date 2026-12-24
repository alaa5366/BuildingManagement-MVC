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
/// Covers the <c>Generate</c> action of <see cref="WhatsAppController"/>: the impersonation
/// guard, not-found and error redirects, the WhatsApp result view, the in-app notification it
/// publishes (including the welcome and long-message bodies) and the audit entry it writes.
/// </summary>
public sealed class WhatsAppControllerGenerateCoverageS22
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";

    [Fact]
    public async Task Generate_WhenImpersonated_IsForbidden()
    {
        var controller = CreateController(CreateOptions(), impersonated: true);

        var result = await controller.Generate(ApartmentId, "general", null, null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Generate_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController(CreateOptions())
            .Generate(ApartmentId, "general", null, null, null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Generate_ForAnUnknownApartment_ReturnsNotFound()
    {
        var options = CreateOptions();
        await SeedAsync(options);

        var result = await CreateController(options)
            .Generate("missing", "general", null, null, null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Generate_WithAnUnknownTemplate_RedirectsWithAnError()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.Generate(ApartmentId, "missing", null, null, null, null);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("قالب رسالة WhatsApp غير صالح.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Generate_WhenWhatsAppIsDisabled_RedirectsWithAnError()
    {
        var options = CreateOptions();
        await SeedAsync(options, enableWhatsApp: false);
        var controller = CreateController(options);

        var result = await controller.Generate(ApartmentId, "general", null, null, null, null);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("خدمة WhatsApp معطلة من إعدادات النظام.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Generate_WithAnInvalidApartmentPhone_RedirectsWithAnError()
    {
        var options = CreateOptions();
        await SeedAsync(options, phone: "12");
        var controller = CreateController(options);

        var result = await controller.Generate(ApartmentId, "general", null, null, null, null);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("رقم هاتف الشقة غير صالح لإنشاء رابط WhatsApp.", controller.TempData["Error"]);
    }

    [Fact]
    public async Task Generate_WithValidInput_ReturnsTheResultAndPublishesTheDraft()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var audit = CreateAuditLogger();
        var controller = CreateController(options, audit: audit);

        var result = await controller.Generate(ApartmentId, "reminder", "500", "note", "share", "message");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("Result", view.ViewName);
        var model = Assert.IsType<WhatsAppResultViewModel>(view.Model);
        await using var db = new AppDbContext(options);
        var notification = await db.NotificationMessages.Include(x => x.Recipients).SingleAsync();
        Assert.Equal(model.TemplateName, notification.Title);
        Assert.Equal(model.Message.Trim(), notification.Body);
        Assert.Equal("whatsapp-draft", notification.Origin);
        Assert.Equal(ApartmentId, Assert.Single(notification.Recipients).ApartmentId);
        audit.Verify(x => x.LogAsync(
            "notification.whatsapp_draft_created",
            BuildingId,
            ApartmentId,
            "admin-1",
            "admin",
            It.IsAny<object?>(),
            "info"), Times.Once);
    }

    [Fact]
    public async Task Generate_ForTheWelcomeTemplate_DoesNotPersistBearerLinks()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var controller = CreateController(options);

        var result = await controller.Generate(ApartmentId, "welcome", null, null, null, null);

        Assert.IsType<ViewResult>(result);
        await using var db = new AppDbContext(options);
        var notification = await db.NotificationMessages.SingleAsync();
        Assert.StartsWith("تم تجهيز رسالة الترحيب للشقة رقم 7.", notification.Body);
        Assert.DoesNotContain("UnifiedLogin", notification.Body);
        Assert.DoesNotContain("http", notification.Body);
    }

    [Fact]
    public async Task Generate_ForALongMessage_TruncatesThePersistedBody()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var controller = CreateController(options);

        var result = await controller.Generate(
            ApartmentId, "general", null, null, null, new string('م', 1200));

        Assert.IsType<ViewResult>(result);
        await using var db = new AppDbContext(options);
        var notification = await db.NotificationMessages.SingleAsync();
        Assert.Equal(1000, notification.Body.Length);
        Assert.EndsWith("...", notification.Body);
    }

    private static Mock<IAuditLogger> CreateAuditLogger()
    {
        var audit = new Mock<IAuditLogger>();
        audit.Setup(x => x.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        return audit;
    }

    private static async Task SeedAsync(
        DbContextOptions<AppDbContext> options,
        bool enableWhatsApp = true,
        string phone = "01001234567")
    {
        await using var db = new AppDbContext(options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, BuildingNumber = "BLD-1", Name = "Tower" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "floor-1", Label = "Ground" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId,
            Id = ApartmentId,
            FloorId = "floor-1",
            Number = 7,
            Owner = "Owner One",
            Phone = phone
        });
        db.GlobalApplicationSettings.Add(new GlobalApplicationSettingsEntity
        {
            SettingsId = "global",
            EnableWhatsApp = enableWhatsApp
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
            (audit ?? CreateAuditLogger()).Object);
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
