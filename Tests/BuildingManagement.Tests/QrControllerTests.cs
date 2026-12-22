using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public sealed class QrControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private readonly DbContextOptions<AppDbContext> _options;

    public QrControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;
    }

    [Fact]
    public async Task Index_WhenTheBuildingDoesNotExist_ReturnsNotFound()
    {
        var controller = CreateController();

        var result = await controller.Index();

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Index_WhenTheBuildingExists_ReturnsTheQrPage()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<QrBuildingPageModel>(view.Model);
        Assert.Equal("Tower", model.BuildingName);
        Assert.Equal("1", model.BuildingNumber);
        var apartment = Assert.Single(model.Apartments);
        Assert.Equal(ApartmentId, apartment.ApartmentId);
        Assert.Equal(101, apartment.ApartmentNumber);
    }

    [Fact]
    public async Task ApartmentBadge_ForAnUnknownApartment_ReturnsNotFound()
    {
        await SeedBuildingAsync();

        var result = await CreateController().ApartmentBadge("missing");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ApartmentBadge_ForAnActiveApartment_ReturnsAPng()
    {
        await SeedBuildingAsync();

        var result = await CreateController().ApartmentBadge(ApartmentId);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("image/png", file.ContentType);
        Assert.Equal("QR-1-apt-101.png", file.FileDownloadName);
        Assert.NotEmpty(file.FileContents);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(61)]
    public async Task GenerateAccessLink_WithAnInvalidDuration_ReturnsBadRequest(int minutes)
    {
        await SeedBuildingAsync();

        var result = await CreateController().GenerateAccessLink(ApartmentId, minutes, oneTime: false);

        var badRequest = Assert.IsType<BadRequestObjectResult>(result);
        var errors = Assert.IsType<Microsoft.AspNetCore.Mvc.SerializableError>(badRequest.Value);
        Assert.True(errors.ContainsKey("minutes"));
    }

    [Fact]
    public async Task GenerateAccessLink_ForAnUnknownApartment_ReturnsNotFound()
    {
        await SeedBuildingAsync();

        var result = await CreateController().GenerateAccessLink("missing", 15, oneTime: false);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GenerateAccessLink_ForAnActiveApartment_ReturnsTheAccessLinkView()
    {
        await SeedBuildingAsync();
        var controller = CreateController();

        var result = await controller.GenerateAccessLink(ApartmentId, 15, oneTime: true);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("AccessLinkResult", view.ViewName);
        var link = Assert.IsType<string>(view.ViewData["Link"]);
        Assert.Contains("/QrAccess/Enter?token=", link);
        Assert.NotNull(view.ViewData["ExpiresAt"]);
        Assert.Equal(101, view.ViewData["ApartmentNumber"]);
        Assert.Equal("Tower", view.ViewData["BuildingName"]);
        Assert.Equal("no-store, no-cache, max-age=0", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", controller.Response.Headers.Pragma.ToString());
        Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"].ToString());
    }

    private QrController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        var controller = new QrController(
            new TargetQrService(factory),
            new QrGeneratorService(),
            new QrAuthService(configuration),
            new QrTokenStoreService(factory, NullLogger<QrTokenStoreService>.Instance),
            NullLogger<QrController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                        new Claim(ClaimTypes.Role, "admin"),
                        new Claim(ClaimTypes.Name, "admin"),
                        new Claim("buildingId", BuildingId)
                    }, authenticationType: "TestAuth"))
                }
            }
        };
        return controller;
    }

    private async Task SeedBuildingAsync()
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "floor-1", Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, Number = 101, Owner = "Owner",
            Phone = "+201000000001", FloorId = "floor-1"
        });
        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
