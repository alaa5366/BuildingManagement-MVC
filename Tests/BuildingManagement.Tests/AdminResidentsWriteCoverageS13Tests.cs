using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// S13 coverage for the create and edit write paths of <see cref="AdminResidentsController"/>,
/// including their validation, service-failure and cross-building authorization branches.
/// </summary>
public sealed class AdminResidentsWriteCoverageS13Tests
{
    private const string BuildingId = "b1";

    [Fact]
    public async Task Create_Post_WithValidInput_RedirectsToIndex()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(BuildingId, "a1");
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Create(
            BuildingId, "a1", "New Resident", "01000000009", "01000000009", "new@example.test");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Index), redirect.ActionName);
        Assert.Equal(BuildingId, redirect.RouteValues!["buildingId"]);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task Create_Post_WhenTheApartmentIsMissing_ReturnsTheFormWithAnError()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(BuildingId, "a1");
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Create(
            BuildingId, "missing-apartment", "New Resident", "01000000009", "01000000009", null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.Equal("missing-apartment", controller.ViewBag.ApartmentId);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_WithValidInput_UpdatesTheResidentAndRedirects()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context, "Original Name");
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Edit(
            id, "Updated Name", "01001112223", "01001112223", "updated@example.test", true, true);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        var person = await db.Persons.SingleAsync();
        Assert.Equal("Updated Name", person.DisplayName);
    }

    [Fact]
    public async Task Edit_Post_WhenTheServiceRejectsTheName_ReturnsTheFormWithAnError()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context, "Original Name");
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Edit(id, "X", "01001112223", "01001112223", null, false, false);

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<ResidentEntity>(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Edit_Post_ForResidentInAnotherBuilding_IsForbidden()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentInOtherBuildingAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Edit(id, "Name", "01001112223", "01001112223", null, false, false);

        Assert.IsType<ForbidResult>(result);
    }

    private static async Task<string> CreateResidentAsync(
        ResidentsServiceTestContext context, string name = "Resident One")
    {
        await context.SeedApartmentAsync(BuildingId, "a1");
        var occupancyId = await context.Service.CreateAsync(
            BuildingId, "a1", name, "01001234567", "01001234567", null, true, false,
            Guid.NewGuid().ToString("D"));
        return occupancyId.ToString("D");
    }

    private static async Task<string> CreateResidentInOtherBuildingAsync(ResidentsServiceTestContext context)
    {
        await context.SeedApartmentAsync("b2", "a2");
        var occupancyId = await context.Service.CreateAsync(
            "b2", "a2", "Other Building Resident", "01007778889", "01007778889", null,
            true, false, Guid.NewGuid().ToString("D"));
        return occupancyId.ToString("D");
    }

    private static AdminResidentsController CreateController(
        ResidentsServiceTestContext context, string role, string? buildingId)
    {
        var buildings = new BuildingsService(
            new BuildingSqlStore(context.Factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var controller = new AdminResidentsController(context.Service, buildings);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, role)
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }
}
