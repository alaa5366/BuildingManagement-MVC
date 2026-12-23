using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class AdminResidentsControllerTests
{
    private const string BuildingId = "b1";

    [Fact]
    public async Task Index_AsSuperAdminWithoutBuilding_ShowsTheBuildingChooser()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.Index(null, null);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("ChooseBuilding", view.ViewName);
        Assert.NotNull(view.Model);
    }

    [Fact]
    public async Task Index_AsAdminWithoutBuildingClaim_IsForbidden()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "admin", buildingId: null);

        var result = await controller.Index(null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_ForAnUnknownBuilding_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Index(null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_ReturnsResidentsFilteredBySearch()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(buildingId: BuildingId);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Index(null, "zzz-no-match");

        var view = Assert.IsType<ViewResult>(result);
        var residents = Assert.IsType<List<ResidentEntity>>(view.Model);
        Assert.Empty(residents);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.Equal(BuildingId, controller.ViewBag.BuildingId);
        Assert.True((bool)controller.ViewBag.CanManage);
        Assert.Equal("zzz-no-match", controller.ViewBag.Search);
    }

    [Fact]
    public async Task Details_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Details(Guid.NewGuid().ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Create_WithoutABuilding_IsForbidden()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "admin", buildingId: null);

        var result = await controller.Create(null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Create_ForAnUnknownBuilding_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Create(null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Create_WithABuilding_ReturnsTheForm()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(buildingId: BuildingId);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Create(null, "a1");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Building);
        Assert.Equal("a1", controller.ViewBag.ApartmentId);
        Assert.IsType<Guid>(controller.ViewBag.RegistrationPersonId);
    }

    [Fact]
    public async Task Edit_Get_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Edit(Guid.NewGuid().ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Post_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Edit(Guid.NewGuid().ToString("D"), "Name", "01000000001", "01000000001", null, false, false);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Move_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Move(Guid.NewGuid().ToString("D"), "a1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ChangePin_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .ChangePin(Guid.NewGuid().ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Disable_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Disable(Guid.NewGuid().ToString("D"), "reason");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Enable_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Enable(Guid.NewGuid().ToString("D"), "reason");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Delete_ForAnUnknownResident_ReturnsNotFound()
    {
        await using var context = new ResidentsServiceTestContext();

        var result = await CreateController(context, "admin", BuildingId)
            .Delete(Guid.NewGuid().ToString("D"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Create_Post_ForAnotherBuilding_Forbids()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(buildingId: BuildingId);

        var result = await CreateController(context, "admin", BuildingId)
            .Create("other-building", "a1", "Resident", "01000000001", "01000000001", null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Migrate_AsSuperAdmin_ReturnsTheView()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(buildingId: BuildingId);
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.Migrate();

        Assert.IsType<ViewResult>(result);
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
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
            }
        };
        return controller;
    }
}
