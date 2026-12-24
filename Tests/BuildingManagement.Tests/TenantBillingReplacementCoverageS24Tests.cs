using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the replacement-subscription operation of <see cref="TenantBillingService"/>:
/// every guard clause, the future-dated start clamp and the save-conflict result.
/// </summary>
public sealed class TenantBillingReplacementCoverageS24Tests
{
    [Fact]
    public Task StartNewSubscription_WithATrialCycle_ReturnsInvalidBillingCycle() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Trial);

            Assert.False(result.Success);
            Assert.Equal("InvalidBillingCycle", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_ForANonBillingMember_ReturnsBillingMembershipRequired() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.ViewerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("BillingMembershipRequired", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WhenTheTenantIsNotActive_ReturnsTenantUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.Tenants.SingleAsync()).Status = TenantStatus.Suspended;
            });

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("TenantUnavailable", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WhenTheLatestSubscriptionIsNotCancelled_ReturnsReplacementNotAllowed() =>
        RunAsync(async (_, seed, service) =>
        {
            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("ReplacementSubscriptionNotAllowed", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WithAPendingPayment_ReturnsPaymentAlreadyPending() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            await TenantBillingSupportCoverageS24.SeedPaymentWithProofAsync(factory, seed);

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("PaymentAlreadyPending", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WithAnInactivePlan_ReturnsPlanUnavailable() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.SubscriptionPlans.SingleAsync()).IsActive = false;
            });

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("PlanUnavailable", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WithAZeroPricePlan_ReturnsNoPaymentDue() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                (await db.SubscriptionPlans.SingleAsync()).AnnualPrice = 0m;
            });

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Annual);

            Assert.False(result.Success);
            Assert.Equal("NoPaymentDue", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WhenTheCancelledSubscriptionWasCreatedInTheFuture_ClampsTheStart() =>
        RunAsync(async (factory, seed, service) =>
        {
            var future = DateTime.UtcNow.AddHours(1);
            await TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
            {
                var latest = await db.Subscriptions.SingleAsync();
                latest.Status = SubscriptionStatus.Cancelled;
                latest.CreatedAtUtc = future;
            });

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.True(result.Success);
            await using var db = factory.CreateDbContext();
            var replacement = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == result.SubscriptionId);
            Assert.True(replacement.CreatedAtUtc > future);
            Assert.Equal(replacement.CreatedAtUtc, replacement.StartedAtUtc);
            Assert.Equal(replacement.CreatedAtUtc, replacement.CurrentPeriodEndUtc);
        });

    [Fact]
    public Task StartNewSubscription_WhenTheSaveConflicts_ReturnsSubscriptionStartConflict() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            factory.ThrowOnSave = true;

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("SubscriptionStartConflict", result.Error);
        });

    [Fact]
    public Task StartNewSubscription_WhenAConcurrentSaveOccurs_ReturnsSubscriptionStartConflict() =>
        RunAsync(async (factory, seed, service) =>
        {
            await CancelLatestAsync(factory);
            factory.ThrowOnSave = true;
            factory.SaveException = new DbUpdateConcurrencyException("simulated");

            var result = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, seed.PlanId, SubscriptionBillingCycle.Monthly);

            Assert.False(result.Success);
            Assert.Equal("SubscriptionStartConflict", result.Error);
        });

    private static Task CancelLatestAsync(TestDbContextFactoryCoverageS24 factory) =>
        TenantBillingSupportCoverageS24.MutateAsync(factory, async db =>
        {
            var latest = await db.Subscriptions.SingleAsync();
            latest.Status = SubscriptionStatus.Cancelled;
            latest.CancelledAtUtc = DateTime.UtcNow;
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
