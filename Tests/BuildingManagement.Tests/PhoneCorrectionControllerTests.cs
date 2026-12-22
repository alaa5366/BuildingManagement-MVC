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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class PhoneCorrectionControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly PersonPhoneCorrectionService _service;

    public PhoneCorrectionControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _service = new PersonPhoneCorrectionService(new TestDbContextFactory(_options), Mock.Of<IAuditLogger>());
    }

    [Fact]
    public async Task Request_Get_ReturnsTheFormWithBuildings()
    {
        var controller = CreateController();

        var result = await controller.GetRequestPage();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.Model);
        Assert.NotNull(controller.ViewBag.Buildings);
    }

    [Fact]
    public async Task Request_Post_CreatesThePendingRequestForAnActiveOccupant()
    {
        var personId = await SeedOccupantAsync();
        var controller = CreateController();

        var result = await controller.SubmitRequest(
            "+201000000001", "+201000000002", BuildingId, ApartmentId);

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotNull(view.ViewData["Message"]);
        await using var db = new AppDbContext(_options);
        var request = await db.PersonPhoneChangeRequests.SingleAsync();
        Assert.Equal(personId, request.PersonId);
        Assert.Equal("+201000000002", request.RequestedPhone);
        Assert.Equal(0, request.Status);
    }

    [Fact]
    public async Task Index_AsSuperAdmin_ReturnsEveryPendingRequest()
    {
        await SeedOccupantAsync();
        await _service.SubmitAsync("+201000000001", "+201000000002", BuildingId, ApartmentId);
        var controller = CreateController("superadmin");

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var items = Assert.IsType<List<PhoneCorrectionQueueItem>>(view.Model);
        Assert.Single(items);
    }

    [Fact]
    public async Task Index_AsAdmin_ReturnsRequestsForOwnBuildingsOnly()
    {
        await SeedOccupantAsync();
        await _service.SubmitAsync("+201000000001", "+201000000002", BuildingId, ApartmentId);
        var authorized = CreateController("admin", BuildingId);
        var unauthorized = CreateController("admin", "other-building");

        Assert.Single(Assert.IsType<List<PhoneCorrectionQueueItem>>(
            Assert.IsType<ViewResult>(await authorized.Index()).Model));
        Assert.Empty(Assert.IsType<List<PhoneCorrectionQueueItem>>(
            Assert.IsType<ViewResult>(await unauthorized.Index()).Model));
    }

    [Fact]
    public async Task Review_WithoutAReviewerClaim_IsForbidden()
    {
        var controller = CreateController("superadmin", includeNameIdentifier: false);

        var result = await controller.Review(Guid.NewGuid(), true, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Review_AsAdminWithoutTheRequestedBuilding_IsForbidden()
    {
        var controller = CreateController("admin", BuildingId, formBuildingId: null);

        var result = await controller.Review(Guid.NewGuid(), true, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Review_AsSuperAdmin_RedirectsToTheQueue()
    {
        await SeedOccupantAsync();
        await _service.SubmitAsync("+201000000001", "+201000000002", BuildingId, ApartmentId);
        Guid requestId;
        await using (var db = new AppDbContext(_options))
        {
            requestId = (await db.PersonPhoneChangeRequests.SingleAsync()).RequestId;
        }
        var controller = CreateController("superadmin");

        var result = await controller.Review(requestId, approve: true, reason: "verified");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(PhoneCorrectionController.Index), redirect.ActionName);
        Assert.True(controller.TempData.ContainsKey("Message") || controller.TempData.ContainsKey("Error"));
    }

    private PhoneCorrectionController CreateController(
        string role = "admin", string? buildingId = null, bool includeNameIdentifier = true,
        string? formBuildingId = "")
    {
        var buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var controller = new PhoneCorrectionController(_service, buildings);
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (includeNameIdentifier)
            claims.Add(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")));
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        httpContext.Request.ContentType = "application/x-www-form-urlencoded";
        httpContext.Request.Form = formBuildingId is null
            ? FormCollection.Empty
            : new FormCollection(new Dictionary<string, Microsoft.Extensions.Primitives.StringValues>
            {
                ["buildingId"] = formBuildingId
            });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<Guid> SeedOccupantAsync()
    {
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = ApartmentId, Number = 1 });
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Resident", PrimaryPhone = "+201000000001",
            CreatedAtUtc = DateTime.UtcNow
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = BuildingId, ApartmentId = ApartmentId,
            PersonId = personId, ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return personId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
