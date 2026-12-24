using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the successful and failing paths of <see cref="TenantBillingController"/>:
/// billing projection, payment submission, replacement subscription and proof download.
/// </summary>
public sealed class TenantBillingControllerCoverageS24Tests
{
    [Fact]
    public async Task Index_ForAnOwner_ProjectsTheBillingSummary()
    {
        await RunAsync(async (factory, seed) =>
        {
            await TenantBillingSupportCoverageS24.SeedPaymentWithProofAsync(factory, seed);
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var view = Assert.IsType<ViewResult>(await controller.Index(default));
            var model = Assert.IsType<TenantBillingIndexVm>(view.Model);

            Assert.Equal("S24 Billing Tenant", model.TenantName);
            Assert.Equal("S24-TENANT", model.TenantKey);
            Assert.Equal("Owner", model.TenantRole);
            Assert.Equal("S24 Plan", model.PlanName);
            var payment = Assert.Single(model.Payments);
            Assert.Equal("BankTransfer", payment.Method);
            Assert.Equal("Monthly", payment.BillingCycle);
            Assert.Equal("PendingReview", payment.Status);
            Assert.NotNull(payment.PaymentProofId);
            Assert.Single(model.AvailablePlans);
        });
    }

    [Fact]
    public async Task SubmitPayment_WhenTheServiceSucceeds_RedirectsWithASuccessMessage()
    {
        await RunAsync(async (factory, seed) =>
        {
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.SubmitPayment(new TenantPaymentSubmissionVm
            {
                BillingCycle = SubscriptionBillingCycle.Monthly,
                Method = ManualPaymentMethod.BankTransfer,
                ExternalReference = "S24-REF",
                ProofFile = TenantBillingSupportCoverageS24.PdfProof()
            }, default);

            var redirect = Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal(nameof(TenantBillingController.Index), redirect.ActionName);
            Assert.NotNull(controller.TempData["Success"]);
            await using var db = factory.CreateDbContext();
            Assert.Equal("S24-REF", (await db.ManualPayments.SingleAsync()).ExternalReference);
        });
    }

    [Fact]
    public async Task SubmitPayment_WhenTheServiceRejects_MapsTheErrorCode()
    {
        await RunAsync(async (factory, seed) =>
        {
            await TenantBillingSupportCoverageS24.SeedPaymentWithProofAsync(factory, seed);
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.SubmitPayment(new TenantPaymentSubmissionVm
            {
                BillingCycle = SubscriptionBillingCycle.Monthly,
                Method = ManualPaymentMethod.Cash,
                ProofFile = TenantBillingSupportCoverageS24.PdfProof()
            }, default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("A payment is already awaiting review for this subscription.", controller.TempData["Error"]);
        });
    }

    [Fact]
    public async Task SubmitPayment_WithAnUnknownErrorCode_UsesTheGenericMessage()
    {
        await RunAsync(async (factory, seed) =>
        {
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.SubmitPayment(new TenantPaymentSubmissionVm
            {
                BillingCycle = (SubscriptionBillingCycle)99,
                Method = ManualPaymentMethod.Cash,
                ProofFile = TenantBillingSupportCoverageS24.PdfProof()
            }, default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("The payment could not be submitted. Review the information and try again.",
                controller.TempData["Error"]);
        });
    }

    [Fact]
    public async Task StartNewSubscription_AfterCancellation_RedirectsWithASuccessMessage()
    {
        await RunAsync(async (factory, seed) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Subscriptions.SingleAsync()).Status = SubscriptionStatus.Cancelled;
            });
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.StartNewSubscription(
                seed.PlanId, SubscriptionBillingCycle.Annual, default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.NotNull(controller.TempData["Success"]);
            await using var db = factory.CreateDbContext();
            Assert.Equal(2, await db.Subscriptions.CountAsync());
        });
    }

    [Fact]
    public async Task StartNewSubscription_WhenNotAllowed_MapsTheErrorCode()
    {
        await RunAsync(async (factory, seed) =>
        {
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.StartNewSubscription(
                seed.PlanId, SubscriptionBillingCycle.Monthly, default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("A new subscription can only be started after the previous subscription is cancelled.",
                controller.TempData["Error"]);
        });
    }

    [Fact]
    public async Task DownloadProof_ForAnOwnerAndASuperAdmin_ServesThePrivateFileWithHardeningHeaders()
    {
        await RunAsync(async (factory, seed) =>
        {
            var (_, proofId) = await TenantBillingSupportCoverageS24.SeedPaymentWithProofAsync(factory, seed);
            var service = TenantBillingSupportCoverageS24.CreateService(factory, seed.Root);

            var owner = CreateController(service, seed.TenantId, seed.OwnerId);
            var ownerFile = Assert.IsType<PhysicalFileResult>(await owner.DownloadProof(proofId, default));
            Assert.Equal("application/pdf", ownerFile.ContentType);
            Assert.Equal("receipt.pdf", ownerFile.FileDownloadName);
            Assert.Equal("no-store, no-cache, must-revalidate", owner.Response.Headers["Cache-Control"].ToString());
            Assert.Equal("no-cache", owner.Response.Headers["Pragma"].ToString());
            Assert.Equal("nosniff", owner.Response.Headers["X-Content-Type-Options"].ToString());

            var superAdmin = CreateController(service, null, null, superAdmin: true);
            Assert.IsType<PhysicalFileResult>(await superAdmin.DownloadProof(proofId, default));
        });
    }

    private static TenantBillingController CreateController(
        TenantBillingService billing, Guid? tenantId, Guid? accountId,
        bool superAdmin = false, string role = "tenantbilling")
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, superAdmin ? "superadmin" : role) };
        if (tenantId is not null) claims.Add(new Claim("tenant_id", tenantId.Value.ToString("D")));
        if (accountId is not null) claims.Add(new Claim(ClaimTypes.NameIdentifier, accountId.Value.ToString("D")));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        return new TenantBillingController(billing, NullLogger<TenantBillingController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object)
        };
    }

    private static async Task RunAsync(
        Func<TestDbContextFactoryCoverageS24, TenantBillingSeedCoverageS24, Task> body)
    {
        var factory = new TestDbContextFactoryCoverageS24(TestOptionsCoverageS24.Create());
        var seed = await TenantBillingSupportCoverageS24.SeedAsync(factory);
        try
        {
            await body(factory, seed);
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }
}
