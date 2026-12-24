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
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the recovery-QR actions of <see cref="AdminAptsController"/>: issuing a resident
/// recovery code and cancelling it, including the not-found and error branches.
/// </summary>
public sealed class AdminAptsControllerRecoveryCoverageS12Tests
{
    private const string BuildingId = "building-1";
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly ApartmentRecoveryService _recovery;
    private readonly TargetQrService _targetQr;
    private readonly QrSecurityService _qrSecurity;

    public AdminAptsControllerRecoveryCoverageS12Tests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        _buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var targetQr = new TargetQrService(factory);
        _targetQr = targetQr;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        var qrSecurity = new QrSecurityService(factory, configuration, NullLogger<QrSecurityService>.Instance);
        _qrSecurity = qrSecurity;
        _recovery = new ApartmentRecoveryService(
            targetQr,
            new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance),
            qrSecurity,
            new QrGeneratorService(),
            new Mock<IAuditLogger>().Object);
    }

    [Fact]
    public async Task GenerateRecoveryQr_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().GenerateRecoveryQr("apt-1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task GenerateRecoveryQr_WhenTheApartmentHasNoPhone_RedirectsWithAnError()
    {
        await SeedApartmentAsync(phone: "");
        var controller = CreateController();

        var result = await controller.GenerateRecoveryQr("apt-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminAptsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task GenerateRecoveryQr_ForARecoverableApartment_ReturnsTheRecoveryView()
    {
        await SeedRecoverableApartmentAsync();
        var controller = CreateController();

        var result = await controller.GenerateRecoveryQr("apt-1");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("RecoveryQr", view.ViewName);
        Assert.Equal("apt-1", controller.ViewBag.ApartmentId);
        Assert.Equal(5, controller.ViewBag.ExpiresInMinutes);
        Assert.False(string.IsNullOrEmpty(controller.ViewBag.QrBase64 as string));
        Assert.Equal("no-store, no-cache, must-revalidate", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", controller.Response.Headers.Pragma.ToString());
        Assert.Equal("no-referrer", controller.Response.Headers["Referrer-Policy"].ToString());
    }

    [Fact]
    public async Task CancelRecoveryQr_ForAnUnknownApartment_ReturnsNotFound()
    {
        var result = await CreateController().CancelRecoveryQr("apt-1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task CancelRecoveryQr_WithoutAnActiveToken_RedirectsWithInfo()
    {
        await SeedApartmentAsync();
        var controller = CreateController();

        var result = await controller.CancelRecoveryQr("apt-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminAptsController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Info"]);
    }

    [Fact]
    public async Task CancelRecoveryQr_WithAnActiveToken_RevokesItAndRedirectsWithSuccess()
    {
        await SeedRecoverableApartmentAsync();
        var issued = await _recovery.IssueAsync(BuildingId, "apt-1", "http://localhost", "admin-1");
        Assert.Equal(ApartmentRecoveryOutcome.Issued, issued.Outcome);
        var controller = CreateController();

        var result = await controller.CancelRecoveryQr("apt-1");

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(controller.TempData["Success"]);
    }

    private AdminAptsController CreateController()
    {
        var controller = new AdminAptsController(
            _buildings,
            apartmentLifecycle: null!,
            _qrSecurity,
            _targetQr,
            welcome: null!,
            new Mock<IAuditLogger>().Object,
            _recovery);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId)
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task SeedApartmentAsync(string phone = "01000000001")
    {
        await _buildings.SaveFullAsync(new Building
        {
            Id = BuildingId,
            Name = "Tower",
            BuildingNumber = "1",
            Floors = [new Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new Apartment { Id = "apt-1", FloorId = "f1", Number = 3, Owner = "Owner", Phone = phone }]
        });
    }

    private async Task SeedRecoverableApartmentAsync()
    {
        await SeedApartmentAsync();
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Primary Resident",
            PrimaryPhone = AuthHelpers.NormalizePhone("01000000001"),
            CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = Guid.NewGuid(),
            PersonId = personId,
            AccountStatus = 1,
            CreatedAtUtc = DateTime.UtcNow
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = BuildingId,
            ApartmentId = "apt-1",
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = true,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            RecordedAtUtc = DateTime.UtcNow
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
