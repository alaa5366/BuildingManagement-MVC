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

namespace BuildingManagement.Tests;

public sealed class SaasPlatformBillingControllerTests : IDisposable
{
    private readonly string _root;
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly Mock<IAuditLogger> _audit = new();

    public SaasPlatformBillingControllerTests()
    {
        _root = Path.Combine(Path.GetTempPath(), "bm-billing-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "wwwroot"));
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(
                Microsoft.EntityFrameworkCore.Diagnostics.InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch { /* best effort cleanup */ }
    }

    [Fact]
    public async Task Payments_ReturnsPendingPayments()
    {
        var paymentId = await SeedTenantAndPaymentAsync();
        var controller = CreateController();

        var result = await controller.Payments(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var payments = Assert.IsType<List<PlatformPaymentListItemVm>>(view.Model);
        var payment = Assert.Single(payments);
        Assert.Equal(paymentId, payment.PaymentId);
        Assert.Equal("Tower Tenant", payment.TenantName);
        Assert.Equal("EGP", payment.CurrencyCode);
    }

    [Fact]
    public async Task Payments_WithoutPendingPayments_ReturnsAnEmptyList()
    {
        var result = await CreateController().Payments(CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Empty(Assert.IsType<List<PlatformPaymentListItemVm>>(view.Model));
    }

    [Fact]
    public async Task ReviewPayment_Get_ForAnUnknownPayment_ReturnsNotFound()
    {
        var result = await CreateController().ReviewPayment(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task ReviewPayment_Get_ForAnExistingPayment_ReturnsTheReview()
    {
        var paymentId = await SeedTenantAndPaymentAsync();

        var result = await CreateController().ReviewPayment(paymentId, CancellationToken.None);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<PlatformPaymentReviewVm>(view.Model);
        Assert.Equal(paymentId, model.PaymentId);
        Assert.Equal("Tower Tenant", model.TenantName);
    }

    [Fact]
    public async Task ReviewPayment_Post_ForAnUnknownPayment_RedirectsBackWithAnError()
    {
        var controller = CreateController();
        var paymentId = Guid.NewGuid();

        var result = await controller.ReviewPayment(paymentId, approve: true, "notes", CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(SaasPlatformController.ReviewPayment), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task DownloadPaymentProof_ForAnUnknownPayment_ReturnsNotFound()
    {
        var result = await CreateController().DownloadPaymentProof(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<NotFoundResult>(result);
    }

    private SaasPlatformController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var env = new Mock<IWebHostEnvironment>();
        env.SetupGet(item => item.ContentRootPath).Returns(_root);
        env.SetupGet(item => item.WebRootPath).Returns(Path.Combine(_root, "wwwroot"));
        var controller = new SaasPlatformController(
            queries: new SaasPlatformQueryService(factory),
            plans: null!,
            demoRequests: null!,
            provisioning: null!,
            billing: new TenantBillingService(factory, env.Object, NullLogger<TenantBillingService>.Instance),
            memberships: null!,
            tenantStatus: null!,
            subscriptionAdministration: null!,
            audit: _audit.Object,
            logger: NullLogger<SaasPlatformController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
                new Claim(ClaimTypes.Role, "superadmin")
            }, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private async Task<Guid> SeedTenantAndPaymentAsync()
    {
        var tenantId = Guid.NewGuid();
        var paymentId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId, TenantKey = "tower", Name = "Tower Tenant",
            Status = TenantStatus.Active, CreatedAtUtc = DateTime.UtcNow
        });
        db.ManualPayments.Add(new ManualPaymentEntity
        {
            PaymentId = paymentId, TenantId = tenantId, SubscriptionId = Guid.NewGuid(),
            Amount = 150m, CurrencyCode = "EGP", Method = ManualPaymentMethod.BankTransfer,
            RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
            Status = ManualPaymentStatus.PendingReview,
            SubmittedAtUtc = DateTime.UtcNow, CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return paymentId;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
