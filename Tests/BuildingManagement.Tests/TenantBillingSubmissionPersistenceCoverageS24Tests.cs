using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the persistence half of <see cref="TenantBillingService.SubmitPaymentAsync"/>:
/// proof signature variants, reference deduplication, plan guards and file cleanup on failures.
/// </summary>
public sealed class TenantBillingSubmissionPersistenceCoverageS24Tests
{
    [Fact]
    public Task SubmitPayment_WithADuplicateExternalReference_ReturnsDuplicateExternalReference() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                var now = DateTime.UtcNow;
                db.ManualPayments.Add(new ManualPaymentEntity
                {
                    PaymentId = Guid.NewGuid(),
                    TenantId = seed.TenantId,
                    SubscriptionId = seed.SubscriptionId,
                    Amount = 100m,
                    CurrencyCode = "EGP",
                    Method = ManualPaymentMethod.Cash,
                    RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
                    Status = ManualPaymentStatus.Approved,
                    ExternalReference = "DUPLICATE-REF",
                    SubmittedAtUtc = now,
                    CreatedAtUtc = now
                });
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, "DUPLICATE-REF",
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("DuplicateExternalReference", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WhenThePlanIsMissing_ReturnsPlanUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                db.SubscriptionPlans.RemoveRange(await db.SubscriptionPlans.ToListAsync());
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("PlanUnavailable", result.Error);
        });

    [Fact]
    public Task SubmitPayment_WhenThePlanPriceIsZero_ReturnsNoPaymentDue() =>
        RunAsync(async (factory, seed, service) =>
        {
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.SubscriptionPlans.SingleAsync()).MonthlyPrice = 0m;
            });

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("NoPaymentDue", result.Error);
        });

    [Theory]
    [InlineData("png", ".png", "image/png")]
    [InlineData("jpg", ".jpg", "image/jpeg")]
    public Task SubmitPayment_AcceptsPngAndJpegSignatures(string kind, string extension, string contentType) =>
        RunAsync(async (factory, seed, service) =>
        {
            var file = kind == "png"
                ? TenantBillingSupportCoverageS24.PngProof()
                : TenantBillingSupportCoverageS24.JpegProof();

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Wallet, null, file);

            Assert.True(result.Success);
            await using var db = factory.CreateDbContext();
            var proof = await db.PaymentProofs.SingleAsync();
            Assert.Equal(contentType, proof.ContentType);
            Assert.EndsWith(extension, proof.StorageKey);
        });

    [Fact]
    public Task SubmitPayment_WhenTheSaveConflicts_ReturnsConflictAndCleansTheProofFile() =>
        RunAsync(async (factory, seed, service) =>
        {
            factory.ThrowOnSave = true;

            var result = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.Cash, null,
                TenantBillingSupportCoverageS24.PdfProof());

            Assert.False(result.Success);
            Assert.Equal("PaymentSubmissionConflict", result.Error);
            Assert.Empty(StoredProofFiles(seed));
        });

    [Fact]
    public Task SubmitPayment_WhenAnUnexpectedErrorOccurs_RethrowsAndCleansTheProofFile() =>
        RunAsync(async (factory, seed, service) =>
        {
            factory.ThrowOnSave = true;
            factory.SaveException = new InvalidOperationException("unexpected");

            await Assert.ThrowsAsync<InvalidOperationException>(() => service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Monthly,
                ManualPaymentMethod.Cash, null, TenantBillingSupportCoverageS24.PdfProof()));

            Assert.Empty(StoredProofFiles(seed));
        });

    private static string[] StoredProofFiles(TenantBillingSeedCoverageS24 seed)
    {
        var root = Path.Combine(seed.Root, "App_Data", "Private", "PaymentProofs");
        return Directory.Exists(root)
            ? Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            : Array.Empty<string>();
    }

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
