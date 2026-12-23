using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the tenant billing controller guards: tenant-scoped claims are required,
/// invalid submissions redirect with an error, and unknown proofs are never served.
/// </summary>
public sealed class TenantBillingControllerTests
{
    private readonly TenantBillingService _billing;

    public TenantBillingControllerTests()
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-billing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(root);
        environment.SetupGet(item => item.WebRootPath).Returns(Path.Combine(root, "wwwroot"));
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("tenant-billing-" + Guid.NewGuid().ToString("N"))
            .Options;
        _billing = new TenantBillingService(
            new TestDbContextFactory(options), environment.Object, NullLogger<TenantBillingService>.Instance);
    }

    private TenantBillingController CreateController(bool withTenantClaims = true, string role = "tenantbilling")
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (withTenantClaims)
        {
            claims.Add(new Claim("tenant_id", Guid.NewGuid().ToString("D")));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")));
        }
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new TenantBillingController(_billing, NullLogger<TenantBillingController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    [Fact]
    public async Task Index_WithoutTenantClaims_Forbids()
    {
        var result = await CreateController(withTenantClaims: false).Index(default);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_ForANonMember_Forbids()
    {
        var result = await CreateController().Index(default);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task SubmitPayment_WithoutTenantClaims_Forbids()
    {
        var result = await CreateController(withTenantClaims: false)
            .SubmitPayment(new TenantPaymentSubmissionVm(), default);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task SubmitPayment_WithAnInvalidModel_RedirectsWithAnError()
    {
        var controller = CreateController();
        controller.ModelState.AddModelError("ProofFile", "required");

        var result = await controller.SubmitPayment(new TenantPaymentSubmissionVm(), default);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(TenantBillingController.Index), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task StartNewSubscription_WithoutTenantClaims_Forbids()
    {
        var result = await CreateController(withTenantClaims: false)
            .StartNewSubscription(Guid.NewGuid(), SubscriptionBillingCycle.Monthly, default);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DownloadProof_ForAnUnknownPayment_ReturnsNotFound()
    {
        var result = await CreateController().DownloadProof(Guid.NewGuid(), default);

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
