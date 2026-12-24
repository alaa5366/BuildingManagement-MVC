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
/// S13 coverage for the resident lifecycle and migration actions of <see cref="AdminResidentsController"/>:
/// move, legacy PIN change, disable/enable, delete and the SuperAdmin migration endpoint.
/// </summary>
public sealed class AdminResidentsLifecycleCoverageS13Tests
{
    private const string BuildingId = "b1";

    [Fact]
    public async Task Move_ToAnotherApartment_RedirectsToTheNewOccupancy()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        await context.SeedApartmentAsync(BuildingId, "a2");
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Move(id, "a2");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Edit), redirect.ActionName);
        Assert.NotEqual(id, redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Message"]);
    }

    [Fact]
    public async Task Move_ToAMissingApartment_RedirectsBackWithAnError()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Move(id, "missing");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Edit), redirect.ActionName);
        Assert.Equal(id, redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Move_WithoutATargetApartment_RedirectsBackWithAnError()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Move(id, "");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Edit), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task ChangePin_IsDisabledAndRedirectsToTheProfile()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.ChangePin(id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Edit), redirect.ActionName);
        Assert.Equal(id, redirect.RouteValues!["id"]);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task Disable_RevokesTheResidentScopeAndRedirects()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Disable(id, "Policy violation");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        var assignment = await db.UserRoleAssignments.SingleAsync();
        Assert.NotNull(assignment.RevokedAtUtc);
        Assert.Equal("Policy violation", assignment.RevocationReason);
    }

    [Fact]
    public async Task Enable_RestoresTheResidentScopeAndRedirects()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);
        await controller.Disable(id, null);

        var result = await controller.Enable(id, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        Assert.Single(await db.UserRoleAssignments.Where(item => item.RevokedAtUtc == null).ToListAsync());
    }

    [Fact]
    public async Task Delete_ClosesTheOccupancyAndRedirects()
    {
        await using var context = new ResidentsServiceTestContext();
        var id = await CreateResidentAsync(context);
        var controller = CreateController(context, "admin", BuildingId);

        var result = await controller.Delete(id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminResidentsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        await using var db = context.CreateDb();
        var occupancy = await db.ApartmentOccupancies.SingleAsync();
        Assert.NotNull(occupancy.ValidToUtc);
    }

    [Fact]
    public async Task RunMigration_DryRun_RedirectsToSyncWithSuccess()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.RunMigration(null, "TRUE");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Sync", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Success"]);
    }

    [Fact]
    public async Task RunMigration_RealRun_RedirectsToSyncWithSuccess()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.RunMigration(null, null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Sync", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Success"]);
    }

    [Fact]
    public async Task RunMigration_ForAnUnknownBuilding_RedirectsWithAnError()
    {
        await using var context = new ResidentsServiceTestContext();
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.RunMigration("missing-building", null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Sync", redirect.ControllerName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task RunMigration_WhenAnApartmentHasAmbiguousOccupancies_SetsTheFailureMessage()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(BuildingId, "a1", owner: "Ambiguous Owner");
        await using (var db = context.CreateDb())
        {
            var now = DateTime.UtcNow;
            var firstPerson = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "First", CreatedAtUtc = now };
            var secondPerson = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Second", CreatedAtUtc = now };
            db.Persons.AddRange(firstPerson, secondPerson);
            db.ApartmentOccupancies.AddRange(
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = "a1",
                    PersonId = firstPerson.PersonId, ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now
                },
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = "a1",
                    PersonId = secondPerson.PersonId, ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now
                });
            await db.SaveChangesAsync();
        }
        var controller = CreateController(context, "superadmin", buildingId: null);

        var result = await controller.RunMigration(null, "true");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Error"]);
    }

    private static async Task<string> CreateResidentAsync(ResidentsServiceTestContext context)
    {
        await context.SeedApartmentAsync(BuildingId, "a1");
        var occupancyId = await context.Service.CreateAsync(
            BuildingId, "a1", "Resident One", "01001234567", "01001234567", null, true, false,
            Guid.NewGuid().ToString("D"));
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
