using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using QuestPDF.Infrastructure;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the create/edit/delete and QR-sheet actions of <see cref="BuildingsController"/>
/// that are not exercised by the existing controller tests.
/// </summary>
public sealed class BuildingsControllerCrudCoverageS12Tests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly BuildingCommandService _commands;

    public BuildingsControllerCrudCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        _commands = new BuildingCommandService(_buildings);
    }

    [Fact]
    public async Task Create_WithValidData_CreatesTheBuildingAndRedirectsToDetails()
    {
        var controller = CreateController();

        var result = await controller.Create(
            "Tower A", buildingNumber: null, adminPin: "123456",
            adminWhatsapp: "01000000001", logoUrl: null);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(BuildingsController.Details), redirect.ActionName);
        Assert.NotNull(controller.TempData["Message"]);
        var id = Assert.IsType<string>(redirect.RouteValues!["id"]);
        var building = await _buildings.GetByIdAsync(id);
        Assert.Equal("Tower A", building!.Name);
    }

    [Fact]
    public async Task Edit_Get_AsSuperAdminForAMissingBuilding_ReturnsNotFound()
    {
        var result = await CreateController().Edit("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Edit_Get_AsAdminForAnotherBuilding_Forbids()
    {
        var id = await SeedBuildingAsync();

        var result = await CreateController("admin", buildingId: "another-building").Edit(id);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Edit_Post_WhenTheBuildingNoLongerExists_ReturnsNotFound()
    {
        var result = await CreateController().Edit("missing", "Valid Name", null, null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task QrCodesPdf_ForAKnownBuilding_ReturnsThePdf()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var id = await SeedBuildingAsync();

        var result = await CreateController().QrCodesPdf(id);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("application/pdf", file.ContentType);
        Assert.NotEmpty(file.FileContents);
        Assert.StartsWith("QR-Codes-", file.FileDownloadName);
    }

    [Fact]
    public async Task QrCodesPdf_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var result = await CreateController().QrCodesPdf("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    private BuildingsController CreateController(string role = "superadmin", string? buildingId = null)
    {
        var controller = new BuildingsController(
            _buildings, new QrCodePdfService(), structure: null!, _commands);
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
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<string> SeedBuildingAsync()
    {
        var id = Guid.NewGuid().ToString("N");
        await _buildings.SaveFullAsync(new Building
        {
            Id = id,
            Name = "Tower",
            BuildingNumber = "1",
            AdminWhatsapp = "+201000000001",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments =
            [
                new Apartment { Id = "apt-1", FloorId = "f1", Number = 1, Owner = "Owner One" },
                new Apartment { Id = "apt-2", FloorId = "f1", Number = 2, Owner = "Owner Two", Closed = true }
            ]
        });
        return id;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
