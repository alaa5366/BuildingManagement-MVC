using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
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

    [Theory]
    [InlineData("", "body")]
    [InlineData("title", "")]
    [InlineData("title", "go to /Account/QuickLogin?x=1")]
    [InlineData("title", "see token=abc")]
    public async Task Publish_WithInvalidContent_RedirectsToComposeWithAnError(string title, string body)
    {
        var controller = CreateController(role: "admin");

        var result = await controller.Publish(ApartmentId, title, body);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(NotificationsController.Compose), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Publish_AsAnImpersonatedOrNonAdminUser_IsForbidden()
    {
        var impersonated = CreateController(role: "admin", claims: new[] { new Claim("impersonated", "true") });
        var resident = CreateController(role: "resident", apartmentId: ApartmentId);

        Assert.IsType<ForbidResult>(await impersonated.Publish(ApartmentId, "title", "body"));
        Assert.IsType<ForbidResult>(await resident.Publish(ApartmentId, "title", "body"));
    }

    private NotificationsController CreateController(
        string role = "admin", string? apartmentId = ApartmentId, bool buildingClaim = true,
        IEnumerable<Claim>? claims = null)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
        var controller = new NotificationsController(
            new TargetNotificationsService(new TestDbContextFactory(options)),
            whatsApp: null!,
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
