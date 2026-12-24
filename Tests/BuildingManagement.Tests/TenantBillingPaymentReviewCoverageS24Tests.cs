using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="TenantBillingService.ReviewPaymentAsync"/>: authorization, payment state,
/// tenant/subscription/license guards and the period renewal rules.
/// </summary>
public sealed class TenantBillingPaymentReviewCoverageS24Tests
{
    [Fact]
    public Task ReviewPayment_WithTooLongNotes_ReturnsReviewNotesTooLong() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, new string('n', 1001));

            Assert.False(result.Success);
            Assert.Equal("ReviewNotesTooLong", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WithAnUnknownPayment_ReturnsPaymentNotFound() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.ReviewPaymentAsync(Guid.NewGuid(), seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("PaymentNotFound", result.Error);
        });

    [Fact]
    public Task ReviewPayment_ForAnAlreadyReviewedPayment_ReturnsPaymentAlreadyReviewed() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(
                factory, seed.TenantId, seed.SubscriptionId, ManualPaymentStatus.Approved);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("PaymentAlreadyReviewed", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WhenTheTenantIsMissing_ReturnsTenantUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, Guid.NewGuid(), seed.SubscriptionId);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("TenantUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WhenApprovingAnInactiveTenant_ReturnsTenantUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Tenants.SingleAsync()).Status = TenantStatus.Suspended;
            });

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("TenantUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WhenRejectingForAnInactiveTenant_StillRecordsTheRejection() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Tenants.SingleAsync()).Status = TenantStatus.Suspended;
            });

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, false, "Not verified");

            Assert.True(result.Success);
            await using var db = factory.CreateDbContext();
            Assert.Equal(ManualPaymentStatus.Rejected, (await db.ManualPayments.SingleAsync()).Status);
        });

    [Fact]
    public Task ReviewPayment_WhenTheSubscriptionIsMissing_ReturnsSubscriptionUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, Guid.NewGuid());

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("SubscriptionUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_ForACancelledSubscription_ReturnsSubscriptionUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Subscriptions.SingleAsync()).Status = SubscriptionStatus.Cancelled;
            });

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("SubscriptionUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WhenTheLicenseIsMissing_ReturnsLicenseUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                db.Licenses.RemoveRange(await db.Licenses.ToListAsync());
            });

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("LicenseUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WhenTheLicenseIsRevoked_ReturnsLicenseUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Licenses.SingleAsync()).Status = LicenseStatus.Revoked;
            });

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("LicenseUnavailable", result.Error);
        });

    [Fact]
    public Task ReviewPayment_WithAnInvalidRequestedCycle_ReturnsInvalidBillingCycle() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(
                factory, seed.TenantId, seed.SubscriptionId, cycle: SubscriptionBillingCycle.Trial);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("InvalidBillingCycle", result.Error);
        });

    [Fact]
    public Task ReviewPayment_ForAnActiveSubscriptionWithRemainingPeriod_ExtendsFromTheCurrentEnd() =>
        RunAsync(async (factory, seed, service) =>
        {
            var remainingEnd = DateTime.UtcNow.AddDays(10);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                var subscription = await db.Subscriptions.SingleAsync();
                subscription.Status = SubscriptionStatus.Active;
                subscription.BillingCycle = SubscriptionBillingCycle.Monthly;
                subscription.CurrentPeriodEndUtc = remainingEnd;
            });
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, "Renewal");

            Assert.True(result.Success);
            await using var db = factory.CreateDbContext();
            var renewed = await db.Subscriptions.SingleAsync();
            Assert.Equal(remainingEnd, renewed.CurrentPeriodStartUtc);
            Assert.Equal(remainingEnd.AddMonths(1), renewed.CurrentPeriodEndUtc);
            Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Subscription.Renewed");
        });

    [Fact]
    public Task ReviewPayment_ForAnExpiredPeriod_StartsTheNewPeriodFromNow() =>
        RunAsync(async (factory, seed, service) =>
        {
            var pastEnd = DateTime.UtcNow.AddDays(-2);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                var subscription = await db.Subscriptions.SingleAsync();
                subscription.Status = SubscriptionStatus.Expired;
                subscription.CurrentPeriodEndUtc = pastEnd;
            });
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.True(result.Success);
            await using var db = factory.CreateDbContext();
            var renewed = await db.Subscriptions.SingleAsync();
            Assert.True(renewed.CurrentPeriodStartUtc > pastEnd);
            Assert.Equal(renewed.CurrentPeriodStartUtc.AddMonths(1), renewed.CurrentPeriodEndUtc);
        });

    [Fact]
    public Task ReviewPayment_WhenTheSaveConflicts_ReturnsPaymentReviewConflict() =>
        RunAsync(async (factory, seed, service) =>
        {
            var paymentId = await TenantBillingSupportCoverageS24.SeedPaymentAsync(factory, seed.TenantId, seed.SubscriptionId);
            factory.ThrowOnSave = true;

            var result = await service.ReviewPaymentAsync(paymentId, seed.PlatformId, true, null);

            Assert.False(result.Success);
            Assert.Equal("PaymentReviewConflict", result.Error);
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
