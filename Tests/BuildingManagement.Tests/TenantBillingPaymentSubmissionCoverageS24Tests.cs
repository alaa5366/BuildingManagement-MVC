using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the input, membership and subscription guards of
/// <see cref="TenantBillingService.SubmitPaymentAsync"/> before anything is persisted.
/// </summary>
public sealed class TenantBillingPaymentSubmissionCoverageS24Tests
{
    [Fact]
    public Task SubmitPayment_WithATrialCycle_ReturnsInvalidBillingCycle() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Trial, ManualPaymentMethod.Cash, null, TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("InvalidBillingCycle", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithAnUndefinedMethod_ReturnsInvalidPaymentMethod() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, (ManualPaymentMethod)99, null, TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("InvalidPaymentMethod", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithoutAProof_ReturnsInvalidProofFile() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null, null);

            Assert.False(result.Success);
            Assert.Equal("InvalidProofFile", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithAnEmptyProof_ReturnsInvalidProofFile() =>
        RunAsync(async (_, seed, service) =>
        {
            var empty = new FormFile(Stream.Null, 0, 0, "ProofFile", "receipt.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null, empty);

            Assert.False(result.Success);
            Assert.Equal("InvalidProofFile", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithAnOversizedProof_ReturnsInvalidProofFile() =>
        RunAsync(async (_, seed, service) =>
        {
            var oversized = new FormFile(Stream.Null, 0, (10 * 1024 * 1024) + 1, "ProofFile", "receipt.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null, oversized);

            Assert.False(result.Success);
            Assert.Equal("InvalidProofFile", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithATooLongExternalReference_ReturnsInvalidExternalReference() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, new string('x', 161),
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("InvalidExternalReference", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithAnUnsupportedSignature_ReturnsUnsupportedProofFile() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.UnsupportedProof());

            Assert.False(result.Success);
            Assert.Equal("UnsupportedProofFile", result.Error);
        });

    [Fact]
    public Task SubmitPayment_ForANonBillingMember_ReturnsBillingMembershipRequired() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.ViewerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("BillingMembershipRequired", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WhenTheTenantIsNotActive_ReturnsTenantUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Tenants.SingleAsync()).Status = TenantStatus.Suspended;
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("TenantUnavailable", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WithoutASubscription_ReturnsSubscriptionUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                db.Subscriptions.RemoveRange(await db.Subscriptions.ToListAsync());
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("SubscriptionUnavailable", result.Error);
        });

    [Fact]
    public Task SubmitPayment_ForACancelledSubscription_ReturnsSubscriptionUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Subscriptions.SingleAsync()).Status = SubscriptionStatus.Cancelled;
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("SubscriptionUnavailable", result.Error);
        });

    [Fact]
    public Task SubmitPayment_ForAnUnsupportedSubscriptionStatus_ReturnsSubscriptionUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Subscriptions.SingleAsync()).Status = (SubscriptionStatus)99;
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("SubscriptionUnavailable", result.Error);
        });

    private static async Task RunAsync(
        Func<TestDbContextFactoryCoverageS24, TenantBillingSeedCoverageS24, TenantBillingService, Task> body)
    {
        var factory = new TestDbContextFactoryCoverageS24(TestOptionsCoverageS24.Create());
        var seed = await TenantBillingSupportCoverageS24.SeedAsync(factory);
        try
        {
            await body(factory, seed, TenantBillingSupportCoverageS24.CreateService(factory, seed.Root));
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }
}
