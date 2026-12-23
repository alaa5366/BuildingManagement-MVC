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

public sealed class NotificationsControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";

    [Fact]
    public async Task Index_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateController(buildingClaim: false).Index();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_AsAResidentWithoutAnApartmentClaim_IsForbidden()
    {
        var result = await CreateController(role: "resident", apartmentId: null).Index();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_AsAdmin_ReturnsTheAdminPage()
    {
        var controller = CreateController(role: "admin");

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<PagedResult<Notification>>(view.Model);
        Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
    }

    [Fact]
    public async Task Index_AsResident_ReturnsTheResidentPage()
    {
        var controller = CreateController(role: "resident", apartmentId: ApartmentId);

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<PagedResult<Notification>>(view.Model);
    }

    [Fact]
    public async Task Compose_AsANonAdmin_IsForbidden()
    {
        var result = await CreateController(role: "resident", apartmentId: ApartmentId).Compose();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Compose_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateController(buildingClaim: false).Compose();

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Compose_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var result = await CreateController().Compose();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Compose_ForAnExistingBuilding_ReturnsTheWhatsAppPage()
    {
        var options = CreateDatabaseOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Buildings.Add(new BuildingEntity { Id = BuildingId, BuildingNumber = "BLD-1", Name = "Tower" });
            await db.SaveChangesAsync();
        }

        var result = await CreateController(options: options).Compose();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<WhatsAppIndexViewModel>(view.Model);
        Assert.Equal("Tower", model.BuildingName);
    }

    [Theory]
    [InlineData("", "body")]
    [InlineData("title", "")]
    [InlineData("title", "go to /Account/QuickLogin?x=1")]
    [InlineData("title", "see token=abc")]
    [InlineData("title", "change your pin at /Account/SetPin")]
    public async Task Publish_WithInvalidContent_RedirectsToComposeWithAnError(string title, string body)
    {
        var controller = CreateController(role: "admin");

        var result = await controller.Publish(ApartmentId, title, body);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Compose), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Publish_WithAnOversizedTitleOrBody_RedirectsToComposeWithAnError()
    {
        var controller = CreateController(role: "admin");

        var oversizedTitle = await controller.Publish(ApartmentId, new string('t', 201), "body");
        var oversizedBody = await controller.Publish(ApartmentId, "title", new string('b', 801));

        Assert.IsType<RedirectToActionResult>(oversizedTitle);
        Assert.IsType<RedirectToActionResult>(oversizedBody);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Publish_WithoutABuildingClaim_IsForbidden()
    {
        var result = await CreateController(buildingClaim: false).Publish(ApartmentId, "title", "body");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Publish_AsAnImpersonatedOrNonAdminUser_IsForbidden()
    {
        var impersonated = CreateController(role: "admin", claims: new[] { new Claim("impersonated", "true") });
        var resident = CreateController(role: "resident", apartmentId: ApartmentId);

        Assert.IsType<ForbidResult>(await impersonated.Publish(ApartmentId, "title", "body"));
        Assert.IsType<ForbidResult>(await resident.Publish(ApartmentId, "title", "body"));
    }

    [Fact]
    public async Task MarkReadAndMarkAllRead_WithoutTheRequiredClaims_AreForbidden()
    {
        var noBuilding = CreateController(buildingClaim: false);
        var residentWithoutApartment = CreateController(role: "resident", apartmentId: null);
        var unknownId = Guid.NewGuid().ToString("N");

        Assert.IsType<ForbidResult>(await noBuilding.MarkRead(unknownId, "/Notifications"));
        Assert.IsType<ForbidResult>(await noBuilding.MarkAllRead());
        Assert.IsType<ForbidResult>(await residentWithoutApartment.MarkRead(unknownId, "/Notifications"));
        Assert.IsType<ForbidResult>(await residentWithoutApartment.MarkAllRead());
    }

    [Fact]
    public async Task MarkReadAndMarkAllRead_ForTheAdminScope_Redirect()
    {
        var controller = CreateController(role: "admin");

        var markRead = await controller.MarkRead(Guid.NewGuid().ToString("N"), "/Notifications");
        var markAllRead = await controller.MarkAllRead();

        var readRedirect = Assert.IsType<LocalRedirectResult>(markRead);
        Assert.Equal("/Notifications", readRedirect.Url);
        var allRedirect = Assert.IsType<RedirectToActionResult>(markAllRead);
        Assert.Equal(nameof(NotificationsController.Index), allRedirect.ActionName);
    }

    private static DbContextOptions<AppDbContext> CreateDatabaseOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

    private NotificationsController CreateController(
        string role = "admin", string? apartmentId = ApartmentId, bool buildingClaim = true,
        IEnumerable<Claim>? claims = null, DbContextOptions<AppDbContext>? options = null)
    {
        options ??= CreateDatabaseOptions();
        var factory = new TestDbContextFactory(options);
        var controller = new NotificationsController(
            new TargetNotificationsService(factory),
            new TargetWhatsAppService(factory),
            auditLogger: null!);
        var allClaims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, role),
            new(ClaimTypes.Name, role)
        };
        if (buildingClaim) allClaims.Add(new Claim("buildingId", BuildingId));
        if (apartmentId is not null) allClaims.Add(new Claim("apartmentId", apartmentId));
        if (claims is not null) allClaims.AddRange(claims);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(allClaims, authenticationType: "TestAuth"))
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
