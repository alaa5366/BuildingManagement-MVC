using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class SaasModelConfigurationTests
{
    private static AppDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options);

    [Fact]
    public void PlatformEntities_AreMappedToDedicatedTablesWithTenantScopedUniqueKeys()
    {
        using var db = CreateContext();
        var model = db.GetService<IDesignTimeModel>().Model;

        var tenant = AssertTable<TenantEntity>(model, "Tenants");
        Assert.Contains(tenant.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantKey" }));

        var membership = AssertTable<TenantMembershipEntity>(model, "TenantMemberships");
        Assert.Contains(membership.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantId", "AccountId" }));
        Assert.Contains(membership.GetForeignKeys(), foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(UserAccountEntity));
        Assert.Contains(membership.GetForeignKeys(), foreignKey => foreignKey.PrincipalEntityType.ClrType == typeof(TenantEntity));

        var subscription = AssertTable<SubscriptionEntity>(model, "Subscriptions");
        Assert.Contains(subscription.GetKeys(), key =>
            key.Properties.Select(property => property.Name).SequenceEqual(new[] { "SubscriptionId", "TenantId" }));
        Assert.Contains(subscription.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantId" }) &&
            index.GetFilter() == "[Status] IN (0, 1, 2, 3)");

        var license = AssertTable<LicenseEntity>(model, "Licenses");
        Assert.Contains(license.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Select(property => property.Name).SequenceEqual(new[] { "SubscriptionId", "TenantId" }));

        var payment = AssertTable<ManualPaymentEntity>(model, "ManualPayments");
        Assert.Contains(payment.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Select(property => property.Name).SequenceEqual(new[] { "SubscriptionId", "TenantId" }));
        Assert.Contains(payment.GetIndexes(), index => index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { "TenantId", "ExternalReference" }));

        AssertTable<SubscriptionPlanEntity>(model, "SubscriptionPlans");
        AssertTable<PlanFeatureEntity>(model, "PlanFeatures");
        AssertTable<PaymentProofEntity>(model, "PaymentProofs");
        AssertTable<TenantAuditEventEntity>(model, "TenantAuditEvents");
    }

    [Fact]
    public void TenantAuditEvents_AreAppendOnly()
    {
        using var db = CreateContext();
        var tenant = new TenantEntity
        {
            TenantId = Guid.NewGuid(),
            TenantKey = "tenant-a",
            Name = "Tenant A",
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Tenants.Add(tenant);
        db.SaveChanges();

        var audit = new TenantAuditEventEntity
        {
            TenantAuditEventId = Guid.NewGuid(),
            TenantId = tenant.TenantId,
            EventType = "Tenant.Created",
            OccurredAtUtc = DateTime.UtcNow
        };
        db.TenantAuditEvents.Add(audit);
        db.SaveChanges();

        audit.EventType = "Tenant.Changed";
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());

        db.Entry(audit).State = EntityState.Deleted;
        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    [Fact]
    public void Buildings_HaveOptionalTenantOwnershipWithoutChangingLegacyBuildingKeys()
    {
        using var db = CreateContext();
        var model = db.GetService<IDesignTimeModel>().Model;
        var building = AssertTable<BuildingEntity>(model, "Buildings");

        Assert.Equal(new[] { "Id" }, building.FindPrimaryKey()!.Properties.Select(property => property.Name));
        var tenantId = building.FindProperty(nameof(BuildingEntity.TenantId));
        Assert.NotNull(tenantId);
        Assert.True(tenantId!.IsNullable);
        Assert.Contains(building.GetForeignKeys(), foreignKey =>
            foreignKey.Properties.Select(property => property.Name).SequenceEqual(new[] { nameof(BuildingEntity.TenantId) }) &&
            foreignKey.PrincipalEntityType.ClrType == typeof(TenantEntity) &&
            foreignKey.DeleteBehavior == DeleteBehavior.NoAction);
        Assert.Contains(building.GetIndexes(), index =>
            index.Properties.Select(property => property.Name).SequenceEqual(new[] { nameof(BuildingEntity.TenantId) }) &&
            index.GetDatabaseName() == "IX_Buildings_TenantId");
    }
    private static IEntityType AssertTable<TEntity>(IModel model, string tableName)
    {
        var entity = Assert.IsAssignableFrom<IEntityType>(model.FindEntityType(typeof(TEntity)));
        Assert.Equal(tableName, entity.GetTableName());
        return entity;
    }
}
