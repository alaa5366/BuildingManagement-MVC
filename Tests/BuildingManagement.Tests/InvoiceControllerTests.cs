using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the InvoiceController entry guards: the anonymous verification page must never
/// resolve an unsigned or unknown invoice, and role checks must run before any data access.
/// </summary>
public sealed class InvoiceControllerTests
{
    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("invoice-controller-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static InvoiceController CreateController(
        DbContextOptions<AppDbContext> options, QrSecurityService qr, params (string Type, string Value)[] claims)
    {
        var factory = new TestDbContextFactory(options);
        var controller = new InvoiceController(
            new InvoiceService(factory, new TargetWalletReadService(factory)),
            new InvoicePdfService(),
            new Mock<IAuditLogger>().Object,
            qr);

        var identity = new ClaimsIdentity(
            claims.Select(claim => new Claim(claim.Type, claim.Value)), "Test");
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) }
        };
        return controller;
    }

    private static QrSecurityService CreateQr(DbContextOptions<AppDbContext> options)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        return new QrSecurityService(new TestDbContextFactory(options), configuration,
            NullLogger<QrSecurityService>.Instance);
    }

    [Fact]
    public async Task Verify_WithTamperedSignature_ReturnsNotFound()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options));

        var result = await controller.Verify("INV-1", "not-a-valid-signature");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Verify_WithMissingParameters_ReturnsNotFound()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options));

        Assert.IsType<NotFoundResult>(await controller.Verify(null, null));
    }

    [Fact]
    public async Task Verify_WithValidSignatureButUnknownInvoice_ReturnsNotFound()
    {
        var options = CreateOptions();
        var qr = CreateQr(options);
        var controller = CreateController(options, qr);

        var result = await controller.Verify("INV-UNKNOWN", qr.SignInvoiceVerification("INV-UNKNOWN"));

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Download_AsResidentWithoutBuildingClaim_ReturnsNotFound()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options),
            (ClaimTypes.Role, "resident"), (ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));

        var result = await controller.Download(null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task Download_AsSuperAdminWithoutApartment_ReturnsNotFound()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options),
            (ClaimTypes.Role, "superadmin"), (ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));

        var result = await controller.Download(null, null);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task WhatsApp_AsResident_IsForbidden()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options),
            (ClaimTypes.Role, "resident"), (ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));

        var result = await controller.WhatsApp("A1", null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task WhatsApp_WithoutApartment_ReturnsNotFound()
    {
        var options = CreateOptions();
        var controller = CreateController(options, CreateQr(options),
            (ClaimTypes.Role, "admin"), ("buildingId", "B1"), (ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()));

        var result = await controller.WhatsApp("", null);

        Assert.IsType<NotFoundResult>(result);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
