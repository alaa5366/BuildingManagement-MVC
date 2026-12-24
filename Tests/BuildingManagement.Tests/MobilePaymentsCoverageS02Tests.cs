using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the SuperAdmin mobile payment endpoints: pending-payment listing,
/// approve/reject review with audit, and private payment-proof download.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobilePaymentsCoverageS02Tests
{
    private static readonly string[] PaymentMappings = ["MapPaymentsEndpoints10"];

    private static Task<MobileFinanceTestHostCoverageS02> CreateSuperAdminHostAsync(
        Action<AppDbContext>? seed = null,
        Action<TestIdentityCoverageS02>? customizeClaims = null) =>
        MobileFinanceTestHostCoverageS02.CreateAsync(
            "superadmin", PaymentMappings, seed: seed, customizeClaims: customizeClaims);

    private static ManualPaymentEntity PendingPayment(AppDbContext db, Guid paymentId) => new()
    {
        PaymentId = paymentId,
        TenantId = db.Tenants.Select(item => item.TenantId).Single(),
        SubscriptionId = db.Subscriptions.Select(item => item.SubscriptionId).Single(),
        Amount = 100m, CurrencyCode = "EGP", Method = ManualPaymentMethod.BankTransfer,
        RequestedBillingCycle = SubscriptionBillingCycle.Monthly,
        Status = ManualPaymentStatus.PendingReview, SubmittedAtUtc = DateTime.UtcNow,
        CreatedAtUtc = DateTime.UtcNow, ExternalReference = "REF-1"
    };

    private static PaymentProofEntity Proof(Guid paymentId, string storageKey) => new()
    {
        PaymentProofId = Guid.NewGuid(), PaymentId = paymentId, StorageKey = storageKey,
        OriginalFileName = "receipt.pdf", ContentType = "application/pdf", LengthBytes = 8,
        Sha256 = "hash", UploadedAtUtc = DateTime.UtcNow, UploadedByAccountId = Guid.NewGuid()
    };

    [Fact]
    public async Task Pending_payments_are_listed_for_superadmins()
    {
        var paymentId = Guid.NewGuid();
        await using var host = await CreateSuperAdminHostAsync(db =>
        {
            db.ManualPayments.Add(PendingPayment(db, paymentId));
            db.PaymentProofs.Add(Proof(paymentId, "a/b/c.pdf"));
        });

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/payments");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var items = document.RootElement.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.True(items[0].GetProperty("hasProof").GetBoolean());
    }

    [Fact]
    public async Task Pending_payments_are_forbidden_for_non_superadmins()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("admin", PaymentMappings);

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/payments");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Pending_payments_are_forbidden_for_impersonated_superadmins()
    {
        await using var host = await CreateSuperAdminHostAsync(customizeClaims: identity =>
            identity.Claims.Add(new Claim("impersonated", "true")));

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/payments");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Approving_a_payment_activates_the_subscription_and_license()
    {
        var paymentId = Guid.NewGuid();
        await using var host = await CreateSuperAdminHostAsync(db =>
        {
            var tenantId = db.Tenants.Select(item => item.TenantId).Single();
            var subscriptionId = db.Subscriptions.Select(item => item.SubscriptionId).Single();
            db.ManualPayments.Add(PendingPayment(db, paymentId));
            db.Licenses.Add(new LicenseEntity
            {
                LicenseId = Guid.NewGuid(), TenantId = tenantId, SubscriptionId = subscriptionId,
                LicenseCode = "LIC-1", Status = LicenseStatus.Suspended,
                IssuedAtUtc = DateTime.UtcNow, ValidFromUtc = DateTime.UtcNow,
                ValidUntilUtc = DateTime.UtcNow.AddDays(30)
            });
        });

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/payments/{paymentId:D}/review",
            new { approve = true, reviewNotes = "verified" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var verify = host.CreateDbContext();
        Assert.Equal(ManualPaymentStatus.Approved, (await verify.ManualPayments.SingleAsync()).Status);
        Assert.Equal(LicenseStatus.Active, (await verify.Licenses.SingleAsync()).Status);
        Assert.Equal(3, await verify.TenantAuditEvents.CountAsync());
        Assert.Contains(host.Audit.Calls, call => call.Action == "saas.payment.approved");
    }

    [Fact]
    public async Task Rejecting_a_payment_marks_it_rejected_and_audits_a_warning()
    {
        var paymentId = Guid.NewGuid();
        await using var host = await CreateSuperAdminHostAsync(db =>
            db.ManualPayments.Add(PendingPayment(db, paymentId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/payments/{paymentId:D}/review",
            new { approve = false, reviewNotes = "unreadable proof" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await using var verify = host.CreateDbContext();
        Assert.Equal(ManualPaymentStatus.Rejected, (await verify.ManualPayments.SingleAsync()).Status);
        Assert.Contains(host.Audit.Calls,
            call => call.Action == "saas.payment.rejected" && call.Severity == "warning");
    }

    [Fact]
    public async Task Reviewing_with_oversized_notes_is_rejected()
    {
        var paymentId = Guid.NewGuid();
        await using var host = await CreateSuperAdminHostAsync(db =>
            db.ManualPayments.Add(PendingPayment(db, paymentId)));

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/payments/{paymentId:D}/review",
            new { approve = true, reviewNotes = new string('n', 1001) });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Reviewing_an_unknown_payment_returns_conflict()
    {
        await using var host = await CreateSuperAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/payments/{Guid.NewGuid():D}/review",
            new { approve = true, reviewNotes = (string?)null });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Reviewing_a_payment_is_forbidden_for_non_superadmins()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("admin", PaymentMappings);

        var response = await host.Client.PostAsJsonAsync(
            $"/api/v1/mobile/superadmin/payments/{Guid.NewGuid():D}/review",
            new { approve = true, reviewNotes = (string?)null });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Payment_proof_is_streamed_from_private_storage()
    {
        var paymentId = Guid.NewGuid();
        var storageKey = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}/{Guid.NewGuid():N}.pdf";
        byte[] content = [37, 80, 68, 70, 45, 49, 46, 52];
        await using var host = await CreateSuperAdminHostAsync(db =>
        {
            db.ManualPayments.Add(PendingPayment(db, paymentId));
            db.PaymentProofs.Add(Proof(paymentId, storageKey));
        });
        var proofPath = Path.Combine(host.ContentRoot, "App_Data", "Private", "PaymentProofs",
            storageKey.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(proofPath)!);
        await File.WriteAllBytesAsync(proofPath, content);

        var response = await host.Client.GetAsync(
            $"/api/v1/mobile/superadmin/payments/{paymentId:D}/proof");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/pdf", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(content, await response.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task Payment_proof_returns_not_found_when_the_file_is_gone()
    {
        var paymentId = Guid.NewGuid();
        var storageKey = $"{Guid.NewGuid():N}/{Guid.NewGuid():N}/{Guid.NewGuid():N}.pdf";
        await using var host = await CreateSuperAdminHostAsync(db =>
        {
            db.ManualPayments.Add(PendingPayment(db, paymentId));
            db.PaymentProofs.Add(Proof(paymentId, storageKey));
        });

        var response = await host.Client.GetAsync(
            $"/api/v1/mobile/superadmin/payments/{paymentId:D}/proof");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Payment_proof_returns_not_found_without_a_proof_row()
    {
        await using var host = await CreateSuperAdminHostAsync();

        var response = await host.Client.GetAsync(
            $"/api/v1/mobile/superadmin/payments/{Guid.NewGuid():D}/proof");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
