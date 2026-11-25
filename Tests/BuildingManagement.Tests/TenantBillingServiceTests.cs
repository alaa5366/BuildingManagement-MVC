using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantBillingServiceTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private sealed class Environment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BuildingManagement.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Testing";
        public string ContentRootPath { get; set; } = "";
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    private sealed record SeedData(Guid TenantId, Guid OwnerId, Guid ViewerId, Guid PlatformActorId, Guid SubscriptionId, Guid LicenseId, string Root);

    private static async Task<SeedData> SeedAsync(Factory factory)
    {
        var root = Path.Combine(Path.GetTempPath(), "TenantBillingTests", Guid.NewGuid().ToString("N"));
        var webRoot = Path.Combine(root, "wwwroot");
        Directory.CreateDirectory(webRoot);

        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var ownerPersonId = Guid.NewGuid();
        var viewerPersonId = Guid.NewGuid();
        var platformPersonId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var platformId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var licenseId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.Persons.AddRange(
            new PersonEntity { PersonId = ownerPersonId, DisplayName = "Owner", CreatedAtUtc = now },
            new PersonEntity { PersonId = viewerPersonId, DisplayName = "Viewer", CreatedAtUtc = now },
            new PersonEntity { PersonId = platformPersonId, DisplayName = "Platform", CreatedAtUtc = now });
        db.UserAccounts.AddRange(
            new UserAccountEntity { AccountId = ownerId, PersonId = ownerPersonId, AccountStatus = 1, SecurityStamp = "owner", CreatedAtUtc = now },
            new UserAccountEntity { AccountId = viewerId, PersonId = viewerPersonId, AccountStatus = 1, SecurityStamp = "viewer", CreatedAtUtc = now },
            new UserAccountEntity { AccountId = platformId, PersonId = platformPersonId, AccountStatus = 1, SecurityStamp = "platform", CreatedAtUtc = now });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "superadmin",
            DisplayName = "Platform SuperAdmin",
            IsSystemRole = true,
            IsActive = true
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = platformId,
            RoleKey = "superadmin",
            ScopeType = 0,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "BILLING-TEST",
            Name = "Billing Test Tenant",
            Status = TenantStatus.Active,
            CreatedAtUtc = now
        });
        db.TenantMemberships.AddRange(
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = tenantId,
                AccountId = ownerId,
                Role = TenantMembershipRole.Owner,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now,
                JoinedAtUtc = now
            },
            new TenantMembershipEntity
            {
                MembershipId = Guid.NewGuid(),
                TenantId = tenantId,
                AccountId = viewerId,
                Role = TenantMembershipRole.Viewer,
                Status = TenantMembershipStatus.Active,
                CreatedAtUtc = now,
                JoinedAtUtc = now
            });
        db.SubscriptionPlans.Add(new SubscriptionPlanEntity
        {
            PlanId = planId,
            Code = "BILLING-PLAN",
            Name = "Billing Plan",
            CurrencyCode = "EGP",
            MonthlyPrice = 125m,
            AnnualPrice = 1200m,
            MaxBuildings = 5,
            MaxUsers = 50,
            IsActive = true,
            CreatedAtUtc = now
        });
        db.Subscriptions.Add(new SubscriptionEntity
        {
            SubscriptionId = subscriptionId,
            TenantId = tenantId,
            PlanId = planId,
            BillingCycle = SubscriptionBillingCycle.Trial,
            Status = SubscriptionStatus.Trial,
            PriceAmount = 0m,
            CurrencyCode = "EGP",
            StartedAtUtc = now,
            CurrentPeriodStartUtc = now,
            CurrentPeriodEndUtc = now.AddDays(14),
            TrialStartedAtUtc = now,
            TrialEndsAtUtc = now.AddDays(14),
            CreatedAtUtc = now
        });
        db.Licenses.Add(new LicenseEntity
        {
            LicenseId = licenseId,
            TenantId = tenantId,
            SubscriptionId = subscriptionId,
            LicenseCode = Guid.NewGuid().ToString("N"),
            Status = LicenseStatus.Active,
            IssuedAtUtc = now,
            ValidFromUtc = now,
            ValidUntilUtc = now.AddDays(14)
        });
        await db.SaveChangesAsync();

        return new SeedData(tenantId, ownerId, viewerId, platformId, subscriptionId, licenseId, root);
    }

    private static TenantBillingService CreateService(Factory factory, string root)
    {
        var environment = new Environment
        {
            ContentRootPath = root,
            WebRootPath = Path.Combine(root, "wwwroot")
        };
        return new TenantBillingService(factory, environment, NullLogger<TenantBillingService>.Instance);
    }

    private static FormFile PdfProof()
    {
        var bytes = Encoding.ASCII.GetBytes("%PDF-1.7\nTest receipt payload");
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "ProofFile", "receipt.pdf")
        {
            Headers = new HeaderDictionary(),
            ContentType = "application/pdf"
        };
    }

    [Theory]
    [InlineData(SubscriptionBillingCycle.Quarterly, 345d, 3)]
    [InlineData(SubscriptionBillingCycle.SemiAnnual, 660d, 6)]
    public async Task Approval_uses_configured_intermediate_billing_cycle_price_and_term(SubscriptionBillingCycle cycle, double expectedAmount, int months)
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            await using (var db = factory.CreateDbContext())
            {
                var plan = await db.SubscriptionPlans.SingleAsync();
                plan.QuarterlyPrice = 345m;
                plan.SemiAnnualPrice = 660m;
                await db.SaveChangesAsync();
            }
            var service = CreateService(factory, seed.Root);
            var submitted = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId, cycle, ManualPaymentMethod.BankTransfer, null, PdfProof());
            Assert.True(submitted.Success);
            var approved = await service.ReviewPaymentAsync(submitted.PaymentId!.Value, seed.PlatformActorId, true, "Verified intermediate-cycle receipt");
            Assert.True(approved.Success);
            await using var verify = factory.CreateDbContext();
            var payment = await verify.ManualPayments.SingleAsync();
            Assert.Equal((decimal)expectedAmount, payment.Amount);
            var subscription = await verify.Subscriptions.SingleAsync();
            Assert.Equal(cycle, subscription.BillingCycle);
            Assert.Equal(subscription.CurrentPeriodStartUtc.AddMonths(months), subscription.CurrentPeriodEndUtc);
            Assert.Equal((decimal)expectedAmount, subscription.PriceAmount);
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    [Fact]
    public async Task Submission_uses_server_price_stores_private_proof_and_does_not_activate_subscription()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var service = CreateService(factory, seed.Root);
            var result = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Annual,
                ManualPaymentMethod.BankTransfer, "BANK-REF-001", PdfProof());

            Assert.True(result.Success);
            Assert.NotNull(result.PaymentId);
            var ownerSummary = await service.GetBillingSummaryAsync(seed.TenantId, seed.OwnerId);
            Assert.NotNull(ownerSummary);
            Assert.NotNull(Assert.Single(ownerSummary.Payments).PaymentProofId);
            Assert.Null(await service.GetBillingSummaryAsync(seed.TenantId, seed.ViewerId));

            await using var db = factory.CreateDbContext();
            var payment = await db.ManualPayments.SingleAsync();
            Assert.Equal(1200m, payment.Amount);
            Assert.Equal("EGP", payment.CurrencyCode);
            Assert.Equal(SubscriptionBillingCycle.Annual, payment.RequestedBillingCycle);
            Assert.Equal(ManualPaymentStatus.PendingReview, payment.Status);

            var subscription = await db.Subscriptions.SingleAsync();
            Assert.Equal(SubscriptionStatus.Trial, subscription.Status);
            Assert.Equal(SubscriptionBillingCycle.Trial, subscription.BillingCycle);

            var proof = await db.PaymentProofs.SingleAsync();
            Assert.Equal(payment.PaymentId, proof.PaymentId);
            Assert.Equal(64, proof.Sha256.Length);
            Assert.Equal("application/pdf", proof.ContentType);
            var download = await service.GetProofDownloadAsync(proof.PaymentProofId, seed.TenantId, seed.OwnerId, false);
            Assert.NotNull(download);
            Assert.True(File.Exists(download.FilePath));
            Assert.Null(await service.GetProofDownloadAsync(proof.PaymentProofId, seed.TenantId, seed.ViewerId, false));
            var duplicatePending = await service.SubmitPaymentAsync(seed.TenantId, seed.OwnerId,
                SubscriptionBillingCycle.Monthly, ManualPaymentMethod.BankTransfer, "BANK-REF-002", PdfProof());
            Assert.False(duplicatePending.Success);
            Assert.Equal("PaymentAlreadyPending", duplicatePending.Error);
            Assert.False(download.FilePath.StartsWith(seed.Root + Path.DirectorySeparatorChar + "wwwroot", StringComparison.OrdinalIgnoreCase));
            Assert.Single(await db.TenantAuditEvents.Where(item => item.EventType == "Payment.Submitted").ToListAsync());
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    [Fact]
    public async Task Approval_atomically_converts_trial_activates_subscription_and_renews_license()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var service = CreateService(factory, seed.Root);
            var submission = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Monthly,
                ManualPaymentMethod.Wallet, "WALLET-001", PdfProof());
            Assert.True(submission.Success);

            var reviewed = await service.ReviewPaymentAsync(submission.PaymentId!.Value, seed.PlatformActorId, true, "Verified receipt");
            Assert.True(reviewed.Success);

            await using var db = factory.CreateDbContext();
            var payment = await db.ManualPayments.SingleAsync();
            Assert.Equal(ManualPaymentStatus.Approved, payment.Status);
            Assert.Equal(seed.PlatformActorId, payment.ReviewedByAccountId);
            Assert.NotNull(payment.ReviewedAtUtc);

            var subscription = await db.Subscriptions.SingleAsync();
            Assert.Equal(SubscriptionStatus.Active, subscription.Status);
            Assert.Equal(SubscriptionBillingCycle.Monthly, subscription.BillingCycle);
            Assert.Equal(125m, subscription.PriceAmount);
            Assert.Equal("EGP", subscription.CurrencyCode);
            Assert.True(subscription.CurrentPeriodEndUtc > subscription.CurrentPeriodStartUtc);
            Assert.Equal(subscription.CurrentPeriodStartUtc.AddMonths(1), subscription.CurrentPeriodEndUtc);

            var license = await db.Licenses.SingleAsync();
            Assert.Equal(LicenseStatus.Active, license.Status);
            Assert.Equal(subscription.CurrentPeriodStartUtc, license.ValidFromUtc);
            Assert.Equal(subscription.CurrentPeriodEndUtc, license.ValidUntilUtc);

            Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Payment.Approved");
            Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Subscription.TrialConvertedToPaid");
            Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "License.ActivatedOrRenewed");
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    [Fact]
    public async Task Rejection_does_not_change_trial_or_license_and_viewer_cannot_submit()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var service = CreateService(factory, seed.Root);
            var denied = await service.SubmitPaymentAsync(
                seed.TenantId, seed.ViewerId, SubscriptionBillingCycle.Monthly,
                ManualPaymentMethod.Cash, null, PdfProof());
            Assert.False(denied.Success);
            Assert.Equal("BillingMembershipRequired", denied.Error);

            var submission = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Annual,
                ManualPaymentMethod.Cash, null, PdfProof());
            Assert.True(submission.Success);

            var rejected = await service.ReviewPaymentAsync(submission.PaymentId!.Value, seed.PlatformActorId, false, "Receipt not verifiable");
            Assert.True(rejected.Success);

            await using var db = factory.CreateDbContext();
            Assert.Equal(ManualPaymentStatus.Rejected, (await db.ManualPayments.SingleAsync()).Status);
            Assert.Equal(SubscriptionStatus.Trial, (await db.Subscriptions.SingleAsync()).Status);
            Assert.Equal(SubscriptionBillingCycle.Trial, (await db.Subscriptions.SingleAsync()).BillingCycle);
            Assert.Equal(LicenseStatus.Active, (await db.Licenses.SingleAsync()).Status);
            Assert.Contains(await db.TenantAuditEvents.ToListAsync(), item => item.EventType == "Payment.Rejected");
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    [Fact]
    public async Task Non_platform_actor_cannot_approve_payment()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var service = CreateService(factory, seed.Root);
            var submission = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Monthly,
                ManualPaymentMethod.BankTransfer, null, PdfProof());
            Assert.True(submission.Success);

            var denied = await service.ReviewPaymentAsync(submission.PaymentId!.Value, seed.OwnerId, true, null);
            Assert.False(denied.Success);
            Assert.Equal("PlatformSuperAdminRequired", denied.Error);

            await using var db = factory.CreateDbContext();
            Assert.Equal(ManualPaymentStatus.PendingReview, (await db.ManualPayments.SingleAsync()).Status);
            Assert.Equal(SubscriptionStatus.Trial, (await db.Subscriptions.SingleAsync()).Status);
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    [Fact]
    public async Task Expired_trial_can_be_renewed_by_approved_manual_payment_without_deleting_tenant_data()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var expiredAt = DateTime.UtcNow.AddDays(-2);
            await using (var db = factory.CreateDbContext())
            {
                var subscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.SubscriptionId);
                subscription.Status = SubscriptionStatus.Expired;
                subscription.CurrentPeriodEndUtc = expiredAt;
                subscription.TrialEndsAtUtc = expiredAt;
                var license = await db.Licenses.SingleAsync(item => item.LicenseId == seed.LicenseId);
                license.Status = LicenseStatus.Expired;
                license.ValidUntilUtc = expiredAt;
                await db.SaveChangesAsync();
            }

            var service = CreateService(factory, seed.Root);
            var submission = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Annual,
                ManualPaymentMethod.BankTransfer, "RENEW-AFTER-TRIAL", PdfProof());
            Assert.True(submission.Success);

            var approval = await service.ReviewPaymentAsync(
                submission.PaymentId!.Value, seed.PlatformActorId, true, "Verified renewal");
            Assert.True(approval.Success);

            await using var verify = factory.CreateDbContext();
            var subscriptionAfter = await verify.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.SubscriptionId);
            Assert.Equal(SubscriptionStatus.Active, subscriptionAfter.Status);
            Assert.Equal(SubscriptionBillingCycle.Annual, subscriptionAfter.BillingCycle);
            Assert.Equal(1200m, subscriptionAfter.PriceAmount);
            Assert.True(subscriptionAfter.CurrentPeriodEndUtc > DateTime.UtcNow);

            var licenseAfter = await verify.Licenses.SingleAsync(item => item.LicenseId == seed.LicenseId);
            Assert.Equal(LicenseStatus.Active, licenseAfter.Status);
            Assert.True(licenseAfter.ValidUntilUtc > DateTime.UtcNow);
            Assert.Single(await verify.Tenants.ToListAsync());
            Assert.Contains(await verify.TenantAuditEvents.ToListAsync(), item => item.EventType == "Subscription.TrialConvertedToPaid");
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }
    [Fact]
    public async Task Unsupported_file_signature_is_rejected_before_creating_payment()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        try
        {
            var service = CreateService(factory, seed.Root);
            var bytes = Encoding.ASCII.GetBytes("not a pdf");
            var file = new FormFile(new MemoryStream(bytes), 0, bytes.Length, "ProofFile", "receipt.pdf")
            {
                Headers = new HeaderDictionary(),
                ContentType = "application/pdf"
            };
            var result = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Monthly,
                ManualPaymentMethod.BankTransfer, null, file);
            Assert.False(result.Success);
            Assert.Equal("UnsupportedProofFile", result.Error);
            await using var db = factory.CreateDbContext();
            Assert.Empty(await db.ManualPayments.ToListAsync());
            Assert.Empty(await db.PaymentProofs.ToListAsync());
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }
    /// <summary>Replacement subscriptions preserve cancelled history and require a newly approved payment.</summary>
    [Fact]
    public async Task Cancelled_subscription_can_be_replaced_without_reactivating_a_revoked_license()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var oldSubscriptionCreatedAt = DateTime.MinValue;
        try
        {
            await using (var db = factory.CreateDbContext())
            {
                var oldSubscription = await db.Subscriptions.SingleAsync(item => item.SubscriptionId == seed.SubscriptionId);
                oldSubscriptionCreatedAt = oldSubscription.CreatedAtUtc;
                oldSubscription.Status = SubscriptionStatus.Cancelled;
                oldSubscription.CancelledAtUtc = DateTime.UtcNow;
                var oldLicense = await db.Licenses.SingleAsync(item => item.LicenseId == seed.LicenseId);
                oldLicense.Status = LicenseStatus.Revoked;
                oldLicense.RevokedAtUtc = DateTime.UtcNow;
                oldLicense.RevocationReason = "Legacy subscription was cancelled.";
                await db.SaveChangesAsync();
            }

            var service = CreateService(factory, seed.Root);
            var planId = await GetPlanIdAsync(factory);
            var replacement = await service.StartNewSubscriptionAsync(
                seed.TenantId, seed.OwnerId, planId, SubscriptionBillingCycle.Annual);
            Assert.True(replacement.Success);
            Assert.NotNull(replacement.SubscriptionId);

            await using (var verify = factory.CreateDbContext())
            {
                var replacementSubscription = await verify.Subscriptions.SingleAsync(
                    item => item.SubscriptionId == replacement.SubscriptionId);
                Assert.Equal(SubscriptionStatus.PastDue, replacementSubscription.Status);
                Assert.Equal(SubscriptionBillingCycle.Annual, replacementSubscription.BillingCycle);
                Assert.Equal(1200m, replacementSubscription.PriceAmount);
                Assert.True(replacementSubscription.CreatedAtUtc > oldSubscriptionCreatedAt);
                Assert.Equal(DateTime.UtcNow.Date, replacementSubscription.CurrentPeriodEndUtc.Date);
                var replacementLicense = await verify.Licenses.SingleAsync(
                    item => item.SubscriptionId == replacement.SubscriptionId);
                Assert.Equal(LicenseStatus.Expired, replacementLicense.Status);
                Assert.Equal(LicenseStatus.Revoked,
                    (await verify.Licenses.SingleAsync(item => item.LicenseId == seed.LicenseId)).Status);
            }

            var payment = await service.SubmitPaymentAsync(
                seed.TenantId, seed.OwnerId, SubscriptionBillingCycle.Annual,
                ManualPaymentMethod.BankTransfer, "REPLACEMENT-001", PdfProof());
            Assert.True(payment.Success);
            var approval = await service.ReviewPaymentAsync(
                payment.PaymentId!.Value, seed.PlatformActorId, true, "Replacement subscription payment verified.");
            Assert.True(approval.Success);

            await using var finalDb = factory.CreateDbContext();
            var activeSubscription = await finalDb.Subscriptions.SingleAsync(
                item => item.SubscriptionId == replacement.SubscriptionId);
            Assert.Equal(SubscriptionStatus.Active, activeSubscription.Status);
            Assert.True(activeSubscription.CurrentPeriodEndUtc > DateTime.UtcNow.AddMonths(11));
            var activeLicense = await finalDb.Licenses.SingleAsync(
                item => item.SubscriptionId == replacement.SubscriptionId);
            Assert.Equal(LicenseStatus.Active, activeLicense.Status);
            Assert.Equal(LicenseStatus.Revoked,
                (await finalDb.Licenses.SingleAsync(item => item.LicenseId == seed.LicenseId)).Status);
            Assert.Contains(await finalDb.TenantAuditEvents.ToListAsync(),
                item => item.EventType == "Subscription.ReplacementStarted");
            var summary = await service.GetBillingSummaryAsync(seed.TenantId, seed.OwnerId);
            Assert.NotNull(summary);
            Assert.Contains(summary!.Payments, item => item.PaymentId == payment.PaymentId);
            Assert.NotEmpty(summary.AvailablePlans);
        }
        finally
        {
            if (Directory.Exists(seed.Root)) Directory.Delete(seed.Root, true);
        }
    }

    private static async Task<Guid> GetPlanIdAsync(Factory factory)
    {
        await using var db = factory.CreateDbContext();
        return await db.SubscriptionPlans.Select(item => item.PlanId).SingleAsync();
    }
}
