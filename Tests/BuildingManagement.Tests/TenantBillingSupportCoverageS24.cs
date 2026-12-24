using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>Identifiers created by the tenant billing seed.</summary>
internal sealed record TenantBillingSeedCoverageS24(
    Guid TenantId,
    Guid OwnerId,
    Guid ViewerId,
    Guid PlatformId,
    Guid PlanId,
    Guid SubscriptionId,
    Guid LicenseId,
    string Root);

/// <summary>Builds an isolated tenant-billing database, service and proof files for S24 coverage tests.</summary>
internal static class TenantBillingSupportCoverageS24
{
    public static async Task<TenantBillingSeedCoverageS24> SeedAsync(TestDbContextFactoryCoverageS24 factory)
    {
        var root = Path.Combine(Path.GetTempPath(), "bm-s24-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root, "wwwroot"));

        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var ownerId = Guid.NewGuid();
        var viewerId = Guid.NewGuid();
        var platformId = Guid.NewGuid();
        var planId = Guid.NewGuid();
        var subscriptionId = Guid.NewGuid();
        var licenseId = Guid.NewGuid();
        var ownerPersonId = Guid.NewGuid();
        var viewerPersonId = Guid.NewGuid();
        var platformPersonId = Guid.NewGuid();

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
            TenantKey = "S24-TENANT",
            Name = "S24 Billing Tenant",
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
            Code = "S24-PLAN",
            Name = "S24 Plan",
            CurrencyCode = "EGP",
            MonthlyPrice = 100m,
            QuarterlyPrice = 250m,
            SemiAnnualPrice = 500m,
            AnnualPrice = 900m,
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
        return new TenantBillingSeedCoverageS24(tenantId, ownerId, viewerId, platformId, planId, subscriptionId, licenseId, root);
    }

    public static TenantBillingService CreateService(TestDbContextFactoryCoverageS24 factory, string root)
    {
        var environment = new Mock<IWebHostEnvironment>();
        environment.SetupGet(item => item.ContentRootPath).Returns(root);
        environment.SetupGet(item => item.WebRootPath).Returns(Path.Combine(root, "wwwroot"));
        return new TenantBillingService(factory, environment.Object, NullLogger<TenantBillingService>.Instance);
    }

    public static async Task MutateAsync(TestDbContextFactoryCoverageS24 factory, Func<AppDbContext, Task> mutate)
    {
        await using var db = factory.CreateDbContext();
        await mutate(db);
        await db.SaveChangesAsync();
    }

    /// <summary>Adds one manual payment row and returns its identifier.</summary>
    public static async Task<Guid> SeedPaymentAsync(
        TestDbContextFactoryCoverageS24 factory, Guid tenantId, Guid subscriptionId,
        ManualPaymentStatus status = ManualPaymentStatus.PendingReview,
        SubscriptionBillingCycle cycle = SubscriptionBillingCycle.Monthly)
    {
        var paymentId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using var db = factory.CreateDbContext();
        db.ManualPayments.Add(new ManualPaymentEntity
        {
            PaymentId = paymentId,
            TenantId = tenantId,
            SubscriptionId = subscriptionId,
            Amount = 100m,
            CurrencyCode = "EGP",
            Method = ManualPaymentMethod.Cash,
            RequestedBillingCycle = cycle,
            Status = status,
            SubmittedAtUtc = now,
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
        return paymentId;
    }

    /// <summary>Adds a pending payment with a private proof file and returns both identifiers.</summary>
    public static async Task<(Guid PaymentId, Guid ProofId)> SeedPaymentWithProofAsync(
        TestDbContextFactoryCoverageS24 factory, TenantBillingSeedCoverageS24 seed,
        ManualPaymentStatus status = ManualPaymentStatus.PendingReview)
    {
        var paymentId = Guid.NewGuid();
        var proofId = Guid.NewGuid();
        var fileName = Guid.NewGuid().ToString("N") + ".pdf";
        var storageKey = string.Join("/", seed.TenantId.ToString("N"), paymentId.ToString("N"), fileName);
        var path = Path.Combine(seed.Root, "App_Data", "Private", "PaymentProofs",
            seed.TenantId.ToString("N"), paymentId.ToString("N"), fileName);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        await File.WriteAllBytesAsync(path, Encoding.ASCII.GetBytes("%PDF-1.7\nproof"));

        var now = DateTime.UtcNow;
        await using var db = factory.CreateDbContext();
        db.ManualPayments.Add(new ManualPaymentEntity
        {
            PaymentId = paymentId,
            TenantId = seed.TenantId,
            SubscriptionId = seed.SubscriptionId,
            Amount = 100m,
            CurrencyCode = "EGP",
            Method = ManualPaymentMethod.BankTransfer,
            RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
            Status = status,
            ExternalReference = "REF-" + paymentId.ToString("N"),
            SubmittedAtUtc = now,
            CreatedAtUtc = now
        });
        db.PaymentProofs.Add(new PaymentProofEntity
        {
            PaymentProofId = proofId,
            PaymentId = paymentId,
            StorageKey = storageKey,
            OriginalFileName = "receipt.pdf",
            ContentType = "application/pdf",
            LengthBytes = 14,
            Sha256 = new string('A', 64),
            UploadedAtUtc = now,
            UploadedByAccountId = seed.OwnerId
        });
        await db.SaveChangesAsync();
        return (paymentId, proofId);
    }

    public static FormFile PdfProof() =>
        CreateProof(Encoding.ASCII.GetBytes("%PDF-1.7\nTest receipt payload"), "receipt.pdf", "application/pdf");

    public static FormFile PngProof() =>
        CreateProof(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10, 1, 2, 3 }, "receipt.png", "image/png");

    public static FormFile JpegProof() =>
        CreateProof(new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 }, "receipt.jpg", "image/jpeg");

    public static FormFile UnsupportedProof() =>
        CreateProof(Encoding.ASCII.GetBytes("not a supported proof"), "receipt.bin", "application/octet-stream");

    private static FormFile CreateProof(byte[] bytes, string fileName, string contentType)
    {
        var stream = new MemoryStream(bytes);
        return new FormFile(stream, 0, bytes.Length, "ProofFile", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }
}
