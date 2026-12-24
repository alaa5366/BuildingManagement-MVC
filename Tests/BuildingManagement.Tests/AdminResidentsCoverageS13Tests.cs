using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// S13 coverage for the read and access-control paths of <see cref="AdminResidentsController"/>:
/// building selection, search filtering, details/edit lookups and cross-building authorization.
/// </summary>
public sealed class AdminResidentsCoverageS13Tests
{
    private const string BuildingId = "b1";

    [Fact]
    public async Task Index_AsSuperAdminWithBuilding_ReturnsResidentsForThatBuilding()
    {
        await using var context = new ResidentsServiceTestContext();
        await CreateResidentAsync(context, BuildingId, "a1");
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.Index(BuildingId, null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Single(Assert.IsType<List<ResidentEntity>>(view.Model));
        Assert.NotNull(controller.ViewBag.Building);
        Assert.Equal(BuildingId, controller.ViewBag.BuildingId);
    }

    [Fact]
    public async Task Index_WithSearch_MatchesNamePhoneOrWhatsapp()
    {
        await using var context = new ResidentsServiceTestContext();
        await CreateResidentAsync(context, BuildingId, "a1",
            name: "Searchable Resident", phone: "01005556677");
        var controller = CreateController(context, "admin", BuildingId);

        var byName = Assert.IsType<ViewResult>(await controller.Index(null, "searchable"));
        Assert.Single(Assert.IsType<List<ResidentEntity>>(byName.Model));

        var byPhone = Assert.IsType<ViewResult>(await controller.Index(null, "5556677"));
        Assert.Single(Assert.IsType<List<ResidentEntity>>(byPhone.Model));

        var byWhatsapp = Assert.IsType<ViewResult>(await controller.Index(null, "0100555"));
        Assert.Single(Assert.IsType<List<ResidentEntity>>(byWhatsapp.Model));
    }

    [Fact]
    public async Task Details_ForAccessibleResident_ReturnsViewWithBuildingAndApartment()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context, BuildingId, "a1");
        var controller = CreateController(context, "admin", BuildingId);

        var view = Assert.IsType<ViewResult>(await controller.Details(id));

        Assert.IsType<ResidentEntity>(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.NotNull(controller.ViewBag.Apartment);
    }

    [Fact]
    public async Task Details_ForResidentInAnotherBuilding_IsForbidden()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentInOtherBuildingAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Details(id);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Details_AsSuperAdmin_CanOpenAResidentOfAnyBuilding()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentInOtherBuildingAsync(context);
        var controller = CreateController(context, "superadmin", buildingId: null);

        var view = Assert.IsType<ViewResult>(await controller.Details(id));

        Assert.IsType<ResidentEntity>(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
    }

    [Fact]
    public async Task Edit_Get_ForAccessibleResident_ReturnsTheForm()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context, BuildingId, "a1");
        var controller = CreateController(context, "admin", BuildingId);

        var view = Assert.IsType<ViewResult>(await controller.Edit(id));

        Assert.IsType<ResidentEntity>(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.NotNull(controller.ViewBag.Apartment);
    }

    [Fact]
    public async Task Edit_Get_ForResidentInAnotherBuilding_IsForbidden()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentInOtherBuildingAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Edit(id);

        Assert.IsType<ForbidResult>(result);
    }

    private static async Task<string> CreateResidentAsync(
        ResidentsServiceTestContext context, string buildingId, string apartmentId,
        string name = "Resident One", string phone = "01001234567")
    {
        await context.SeedApartmentAsync(buildingId, apartmentId);
        var occupancyId = await context.Service.CreateAsync(
            buildingId, apartmentId, name, phone, phone, null, true, false,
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
