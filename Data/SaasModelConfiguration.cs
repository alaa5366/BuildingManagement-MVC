using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Data;

/// <summary>Relational mappings and integrity constraints for the additive SaaS platform model.</summary>
internal static class SaasModelConfiguration
{
    /// <summary>Configures the SaaS platform entities, relationships, indexes, and database constraints.</summary>
    /// <param name="mb">The EF Core model builder being configured.</param>
    public static void Configure(ModelBuilder mb)
    {
        mb.Entity<TenantEntity>(e =>
        {
            e.ToTable("Tenants", t => t.HasCheckConstraint("CK_Tenants_Key", "LEN(LTRIM(RTRIM([TenantKey]))) > 0 AND LEN(LTRIM(RTRIM([Name]))) > 0"));
            e.HasKey(x => x.TenantId);
            e.Property(x => x.TenantId).ValueGeneratedNever();
            e.Property(x => x.TenantKey).HasMaxLength(64).IsRequired();
            e.Property(x => x.Name).HasMaxLength(160).IsRequired();
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.UpdatedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => x.TenantKey).IsUnique().HasDatabaseName("UX_Tenants_TenantKey");
            e.HasIndex(x => new { x.Status, x.IsDemo }).HasDatabaseName("IX_Tenants_Status_Demo");
        });

        mb.Entity<TenantMembershipEntity>(e =>
        {
            e.ToTable("TenantMemberships", t => t.HasCheckConstraint("CK_TenantMemberships_Revocation",
                "(([Status] = 3 AND [RevokedAtUtc] IS NOT NULL) OR ([Status] <> 3 AND [RevokedAtUtc] IS NULL))"));
            e.HasKey(x => x.MembershipId);
            e.Property(x => x.MembershipId).ValueGeneratedNever();
            e.Property(x => x.Role).HasConversion<byte>();
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.JoinedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RevokedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<TenantEntity>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<UserAccountEntity>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.TenantId, x.AccountId }).IsUnique().HasDatabaseName("UX_TenantMemberships_Tenant_Account");
            e.HasIndex(x => new { x.AccountId, x.Status }).HasDatabaseName("IX_TenantMemberships_Account_Status");
        });

        mb.Entity<SubscriptionPlanEntity>(e =>
        {
            e.ToTable("SubscriptionPlans", t => t.HasCheckConstraint("CK_SubscriptionPlans_Pricing",
                "[MonthlyPrice] >= 0 AND [QuarterlyPrice] >= 0 AND [SemiAnnualPrice] >= 0 AND [AnnualPrice] >= 0 AND LEN([CurrencyCode]) = 3 AND ([MaxBuildings] IS NULL OR [MaxBuildings] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)"));
            e.HasKey(x => x.PlanId);
            e.Property(x => x.PlanId).ValueGeneratedNever();
            e.Property(x => x.Code).HasMaxLength(40).IsRequired();
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(x => x.MonthlyPrice).HasPrecision(18, 2);
            e.Property(x => x.AnnualPrice).HasPrecision(18, 2);
            e.Property(x => x.QuarterlyPrice).HasPrecision(18, 2);
            e.Property(x => x.SemiAnnualPrice).HasPrecision(18, 2);
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.UpdatedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => x.Code).IsUnique().HasDatabaseName("UX_SubscriptionPlans_Code");
            e.HasIndex(x => new { x.IsActive, x.SortOrder }).HasDatabaseName("IX_SubscriptionPlans_Active_Sort");
        });

        mb.Entity<PlanFeatureEntity>(e =>
        {
            e.ToTable("PlanFeatures", t => t.HasCheckConstraint("CK_PlanFeatures_Limit", "[LimitValue] IS NULL OR [LimitValue] >= 0"));
            e.HasKey(x => x.PlanFeatureId);
            e.Property(x => x.PlanFeatureId).ValueGeneratedNever();
            e.Property(x => x.FeatureKey).HasMaxLength(100).IsRequired();
            e.Property(x => x.ConfigurationJson).HasMaxLength(4000);
            e.HasOne<SubscriptionPlanEntity>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.PlanId, x.FeatureKey }).IsUnique().HasDatabaseName("UX_PlanFeatures_Plan_Feature");
        });

        mb.Entity<SubscriptionEntity>(e =>
        {
            e.ToTable("Subscriptions", t => t.HasCheckConstraint("CK_Subscriptions_Term",
                "[PriceAmount] >= 0 AND LEN([CurrencyCode]) = 3 AND [CurrentPeriodEndUtc] > [CurrentPeriodStartUtc] AND ([TrialEndsAtUtc] IS NULL OR [TrialStartedAtUtc] IS NOT NULL AND [TrialEndsAtUtc] > [TrialStartedAtUtc])"));
            e.HasKey(x => x.SubscriptionId);
            e.Property(x => x.SubscriptionId).ValueGeneratedNever();
            e.Property(x => x.BillingCycle).HasConversion<byte>();
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.PriceAmount).HasPrecision(18, 2);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(x => x.StartedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.CurrentPeriodStartUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.CurrentPeriodEndUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.TrialStartedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.TrialEndsAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.GraceEndsAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.CancelledAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<TenantEntity>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<SubscriptionPlanEntity>().WithMany().HasForeignKey(x => x.PlanId).OnDelete(DeleteBehavior.NoAction);
            e.HasAlternateKey(x => new { x.SubscriptionId, x.TenantId }).HasName("UQ_Subscriptions_Id_Tenant");
            e.HasIndex(x => new { x.TenantId, x.Status, x.CurrentPeriodEndUtc }).HasDatabaseName("IX_Subscriptions_Tenant_Status_End");
            e.HasIndex(x => x.TenantId).IsUnique().HasDatabaseName("UX_Subscriptions_Tenant_Open")
                .HasFilter("[Status] IN (0, 1, 2, 3)");
        });

        mb.Entity<LicenseEntity>(e =>
        {
            e.ToTable("Licenses", t => t.HasCheckConstraint("CK_Licenses_Term", "[ValidUntilUtc] > [ValidFromUtc]"));
            e.HasKey(x => x.LicenseId);
            e.Property(x => x.LicenseId).ValueGeneratedNever();
            e.Property(x => x.LicenseCode).HasMaxLength(64).IsRequired();
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.IssuedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.ValidFromUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.ValidUntilUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.LastValidatedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RevokedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RevocationReason).HasMaxLength(500);
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<TenantEntity>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<SubscriptionEntity>().WithMany()
                .HasForeignKey(x => new { x.SubscriptionId, x.TenantId })
                .HasPrincipalKey(x => new { x.SubscriptionId, x.TenantId })
                .OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.LicenseCode).IsUnique().HasDatabaseName("UX_Licenses_LicenseCode");
            e.HasIndex(x => new { x.TenantId, x.Status, x.ValidUntilUtc }).HasDatabaseName("IX_Licenses_Tenant_Status_Expiry");
        });

        mb.Entity<ManualPaymentEntity>(e =>
        {
            e.ToTable("ManualPayments", t => t.HasCheckConstraint("CK_ManualPayments_Amount",
                "[Amount] > 0 AND LEN([CurrencyCode]) = 3 AND [RequestedBillingCycle] IN (1,2,3,4) AND (([Status] IN (0,3) AND [ReviewedAtUtc] IS NULL AND [ReviewedByAccountId] IS NULL) OR ([Status] IN (1,2,4) AND [ReviewedAtUtc] IS NOT NULL AND [ReviewedByAccountId] IS NOT NULL))"));
            e.HasKey(x => x.PaymentId);
            e.Property(x => x.PaymentId).ValueGeneratedNever();
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.Property(x => x.CurrencyCode).HasMaxLength(3).IsRequired();
            e.Property(x => x.Method).HasConversion<byte>();
            e.Property(x => x.RequestedBillingCycle).HasConversion<byte>()
                .HasDefaultValue(SubscriptionBillingCycle.Monthly)
                .HasSentinel(SubscriptionBillingCycle.Trial);
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.ExternalReference).HasMaxLength(160);
            e.Property(x => x.SubmittedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.ReviewedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.ReviewNotes).HasMaxLength(1000);
            e.Property(x => x.CreatedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasOne<TenantEntity>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<SubscriptionEntity>().WithMany()
                .HasForeignKey(x => new { x.SubscriptionId, x.TenantId })
                .HasPrincipalKey(x => new { x.SubscriptionId, x.TenantId })
                .OnDelete(DeleteBehavior.NoAction);
            e.HasOne<UserAccountEntity>().WithMany().HasForeignKey(x => x.ReviewedByAccountId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.TenantId, x.Status, x.SubmittedAtUtc }).HasDatabaseName("IX_ManualPayments_Tenant_Status_Submitted");
            e.HasIndex(x => x.SubscriptionId).IsUnique().HasFilter("[Status] = 0").HasDatabaseName("UX_ManualPayments_Subscription_Pending");
            e.HasIndex(x => x.ExternalReference).HasDatabaseName("IX_ManualPayments_ExternalReference")
                .HasFilter("[ExternalReference] IS NOT NULL");
            e.HasIndex(x => new { x.TenantId, x.ExternalReference }).IsUnique()
                .HasDatabaseName("UX_ManualPayments_Tenant_ExternalReference")
                .HasFilter("[ExternalReference] IS NOT NULL");
        });

        mb.Entity<PaymentProofEntity>(e =>
        {
            e.ToTable("PaymentProofs", t => t.HasCheckConstraint("CK_PaymentProofs_Metadata",
                "[LengthBytes] > 0 AND LEN([Sha256]) = 64"));
            e.HasKey(x => x.PaymentProofId);
            e.Property(x => x.PaymentProofId).ValueGeneratedNever();
            e.Property(x => x.StorageKey).HasMaxLength(500).IsRequired();
            e.Property(x => x.OriginalFileName).HasMaxLength(255).IsRequired();
            e.Property(x => x.ContentType).HasMaxLength(120).IsRequired();
            e.Property(x => x.Sha256).HasMaxLength(64).IsRequired();
            e.Property(x => x.UploadedAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.HasOne<ManualPaymentEntity>().WithMany().HasForeignKey(x => x.PaymentId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<UserAccountEntity>().WithMany().HasForeignKey(x => x.UploadedByAccountId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => x.PaymentId).IsUnique().HasDatabaseName("UX_PaymentProofs_Payment");
        });

        mb.Entity<TenantAuditEventEntity>(e =>
        {
            e.ToTable("TenantAuditEvents");
            e.HasKey(x => x.TenantAuditEventId);
            e.Property(x => x.TenantAuditEventId).ValueGeneratedNever();
            e.Property(x => x.OccurredAtUtc).HasColumnType("datetime2(3)").HasDefaultValueSql("SYSUTCDATETIME()");
            e.Property(x => x.EventType).HasMaxLength(120).IsRequired();
            e.Property(x => x.ResourceType).HasMaxLength(100);
            e.Property(x => x.ResourceReference).HasMaxLength(200);
            e.Property(x => x.CorrelationId).HasMaxLength(128);
            e.Property(x => x.SafeDetailsJson).HasMaxLength(4000);
            e.HasOne<TenantEntity>().WithMany().HasForeignKey(x => x.TenantId).OnDelete(DeleteBehavior.NoAction);
            e.HasOne<UserAccountEntity>().WithMany().HasForeignKey(x => x.ActorAccountId).OnDelete(DeleteBehavior.NoAction);
            e.HasIndex(x => new { x.TenantId, x.OccurredAtUtc }).HasDatabaseName("IX_TenantAuditEvents_Tenant_Occurred");
        });

        mb.Entity<DemoRequestEntity>(e =>
        {
            e.ToTable("DemoRequests", t => t.HasCheckConstraint("CK_DemoRequests_RequiredText",
                "LEN(LTRIM(RTRIM([Name]))) > 0 AND LEN(LTRIM(RTRIM([Organization]))) > 0 AND LEN(LTRIM(RTRIM([Email]))) > 0 AND [Status] IN (0,1,2,3,4)"));
            e.HasKey(x => x.DemoRequestId);
            e.Property(x => x.DemoRequestId).ValueGeneratedNever();
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Organization).HasMaxLength(160).IsRequired();
            e.Property(x => x.Email).HasMaxLength(254).IsRequired();
            e.Property(x => x.Phone).HasMaxLength(32);
            e.Property(x => x.BuildingCountRange).HasMaxLength(32);
            e.Property(x => x.Message).HasMaxLength(1000);
            e.Property(x => x.Status).HasConversion<byte>();
            e.Property(x => x.SubmittedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.PrivacyConsentAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.UpdatedAtUtc).HasColumnType("datetime2(3)");
            e.Property(x => x.RowVersion).IsRowVersion();
            e.HasIndex(x => new { x.Status, x.SubmittedAtUtc }).HasDatabaseName("IX_DemoRequests_Status_Submitted");
            e.HasIndex(x => x.Email).HasDatabaseName("IX_DemoRequests_Email");
        });
    }
}
