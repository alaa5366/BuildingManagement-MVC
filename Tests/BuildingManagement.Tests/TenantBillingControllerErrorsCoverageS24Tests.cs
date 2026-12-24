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
/// Covers the error branches of <see cref="TenantBillingController"/>: invalid model state,
/// every mapped service error code and a conflicting replacement-subscription start.
/// </summary>
public sealed class TenantBillingControllerErrorsCoverageS24Tests
{
    [Fact]
    public async Task SubmitPayment_WithAnInvalidModel_RedirectsWithAnError()
    {
        await RunAsync(async (factory, seed) =>
        {
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);
            controller.ModelState.AddModelError("ProofFile", "required");

            var result = await controller.SubmitPayment(new TenantPaymentSubmissionVm(), default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Select a billing cycle, payment method and valid proof file.", controller.TempData["Error"]);
        });
    }

    [Theory]
    [InlineData("membership", "Only the tenant Owner or Billing Manager can submit payments.")]
    [InlineData("tenant", "The tenant is not currently available for billing.")]
    [InlineData("subscription", "There is no payable subscription for this tenant.")]
    [InlineData("duplicate", "This payment reference has already been submitted.")]
    [InlineData("plan", "The subscription plan could not be found.")]
    [InlineData("no-due", "The selected plan price is zero; no manual payment is due.")]
    [InlineData("proof", "Upload a proof file no larger than 10 MB.")]
    [InlineData("signature", "Only valid PNG, JPEG or PDF proof files are accepted.")]
    [InlineData("reference", "The external payment reference is too long.")]
    public async Task SubmitPayment_MapsEachServiceErrorToItsMessage(string scenario, string expected)
    {
        await RunAsync(async (factory, seed) =>
        {
            var accountId = seed.OwnerId;
            var model = new TenantPaymentSubmissionVm
            {
                BillingCycle = SubscriptionBillingCycle.Monthly,
                Method = ManualPaymentMethod.Cash,
                ProofFile = TenantBillingSupportCoverageS24.PdfProof()
            };
            switch (scenario)
            {
                case "membership":
                    accountId = seed.ViewerId;
                    break;
                case "tenant":
                    await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
                    {
                        (await db.Tenants.SingleAsync()).Status = TenantStatus.Suspended;
                    });
                    break;
                case "subscription":
                    await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
                    {
                        (await db.Subscriptions.SingleAsync()).Status = SubscriptionStatus.Cancelled;
                    });
                    break;
                case "duplicate":
                    await TenantBillingSupportCoverageS24.SeedPaymentAsync(
                        factory, seed.TenantId, seed.SubscriptionId, ManualPaymentStatus.Approved);
                    await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
                    {
                        (await db.ManualPayments.SingleAsync()).ExternalReference = "S24-DUP";
                    });
                    model.ExternalReference = "S24-DUP";
                    break;
                case "plan":
                    await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
                    {
                        db.SubscriptionPlans.RemoveRange(await db.SubscriptionPlans.ToListAsync());
                    });
                    break;
                case "no-due":
                    await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
                    {
                        (await db.SubscriptionPlans.SingleAsync()).MonthlyPrice = 0m;
                    });
                    break;
                case "proof":
                    model.ProofFile = null;
                    break;
                case "signature":
                    model.ProofFile = TenantBillingSupportCoverageS24.UnsupportedProof();
                    break;
                case "reference":
                    model.ExternalReference = new string('x', 161);
                    break;
            }

            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, accountId);
            await controller.SubmitPayment(model, default);

            Assert.Equal(expected, controller.TempData["Error"]);
        });
    }

    [Fact]
    public async Task StartNewSubscription_WhenAnotherOperationConflicts_MapsTheConflictMessage()
    {
        await RunAsync(async (factory, seed) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Subscriptions.SingleAsync()).Status = SubscriptionStatus.Cancelled;
            });
            factory.ThrowOnSave = true;
            factory.SaveException = new DbUpdateConcurrencyException("simulated");
            var controller = CreateController(
                TenantBillingSupportCoverageS24.CreateService(factory, seed.Root), seed.TenantId, seed.OwnerId);

            var result = await controller.StartNewSubscription(
                seed.PlanId, SubscriptionBillingCycle.Monthly, default);

            Assert.IsType<RedirectToActionResult>(result);
            Assert.Equal("Another subscription operation is in progress. Reload and try again.",
                controller.TempData["Error"]);
        });
    }

    private static TenantBillingController CreateController(
        TenantBillingService billing, Guid? tenantId, Guid? accountId)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, "tenantbilling") };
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
