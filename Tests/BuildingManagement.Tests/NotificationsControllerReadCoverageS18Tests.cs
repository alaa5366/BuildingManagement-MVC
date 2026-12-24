using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the notification read-state actions for admin and resident scopes in S18.
/// </summary>
public sealed class NotificationsControllerReadCoverageS18Tests
{
    private const string BuildingId = "b1";
    private const string ApartmentId = "a1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetNotificationsService _notifications;
    private readonly TargetWhatsAppService _whatsApp;

    public NotificationsControllerReadCoverageS18Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new TestDbContextFactoryCoverageS18(_options);
        _notifications = new TargetNotificationsService(factory);
        _whatsApp = new TargetWhatsAppService(factory);
    }

    [Fact]
    public async Task MarkRead_WithoutAReturnUrl_RedirectsToTheIndexUrl()
    {
        var controller = CreateController();
        var url = new Mock<IUrlHelper>();
        url.Setup(helper => helper.Action(It.IsAny<UrlActionContext>())).Returns("/Notifications");
        controller.Url = url.Object;

        var result = await controller.MarkRead(Guid.NewGuid().ToString("N"), returnUrl: null);

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/Notifications", redirect.Url);
    }

    [Fact]
    public async Task MarkRead_AsAResident_MarksTheNotificationRead()
    {
        await SeedApartmentAsync();
        await _notifications.CreateResidentNotificationAsync(BuildingId, ApartmentId, "Notice", "Body");
        var notice = Assert.Single(
            (await _notifications.GetPageForResidentAsync(BuildingId, ApartmentId)).Items);
        var controller = CreateController(role: "resident", apartmentId: ApartmentId);

        var result = await controller.MarkRead(notice.Id, "/Notifications");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/Notifications", redirect.Url);
        Assert.Equal(0, await _notifications.GetUnreadCountForResidentAsync(BuildingId, ApartmentId));
    }

    [Fact]
    public async Task MarkAllRead_AsAResident_MarksEveryNotificationRead()
    {
        await SeedApartmentAsync();
        await _notifications.CreateResidentNotificationAsync(BuildingId, ApartmentId, "First", "Body");
        await _notifications.CreateResidentNotificationAsync(BuildingId, ApartmentId, "Second", "Body");
        Assert.Equal(2, await _notifications.GetUnreadCountForResidentAsync(BuildingId, ApartmentId));
        var controller = CreateController(role: "resident", apartmentId: ApartmentId);

        var result = await controller.MarkAllRead();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Index), redirect.ActionName);
        Assert.Equal(0, await _notifications.GetUnreadCountForResidentAsync(BuildingId, ApartmentId));
    }

    [Fact]
    public async Task MarkRead_WithAnUnknownNotification_StillRedirects()
    {
        var controller = CreateController();

        var result = await controller.MarkRead(Guid.NewGuid().ToString("N"), "/Notifications");

        var redirect = Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal("/Notifications", redirect.Url);
    }

    private async Task SeedApartmentAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, Number = 1, FloorId = "f1"
        });
        await db.SaveChangesAsync();
    }

    private NotificationsController CreateController(string role = "admin", string? apartmentId = null)
    {
        var controller = new NotificationsController(_notifications, _whatsApp, auditLogger: null!);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Name, role),
            new("buildingId", BuildingId)
        };
        if (apartmentId is not null) claims.Add(new Claim("apartmentId", apartmentId));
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
