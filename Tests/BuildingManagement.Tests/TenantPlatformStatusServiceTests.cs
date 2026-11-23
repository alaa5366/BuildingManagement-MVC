using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class TenantPlatformStatusServiceTests
{
    private sealed class Factory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options =
            new DbContextOptionsBuilder<AppDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(_options));
    }

    private sealed record Seed(Guid TenantId, Guid ActorId);

    private static async Task<Seed> SeedAsync(Factory factory, bool platformAdmin = true,
        TenantStatus status = TenantStatus.Active)
    {
        var now = DateTime.UtcNow;
        var tenantId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var actorId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Platform Operator",
            CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = actorId,
            PersonId = personId,
            AccountStatus = 1,
            SecurityStamp = "platform-test",
            CreatedAtUtc = now
        });
        if (platformAdmin)
        {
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
                AccountId = actorId,
                RoleKey = "superadmin",
                ScopeType = 0,
                ValidFromUtc = now.AddDays(-1),
                GrantedAtUtc = now.AddDays(-1)
            });
        }
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "TENANT-STATUS",
            Name = "Tenant Status Test",
            Status = status,
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
        return new Seed(tenantId, actorId);
    }

    private static TenantPlatformStatusService CreateService(Factory factory) =>
        new(factory, NullLogger<TenantPlatformStatusService>.Instance);

    [Fact]
    public async Task Platform_admin_can_suspend_and_reactivate_with_reason_and_atomic_audit()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var service = CreateService(factory);

        var suspended = await service.SetStatusAsync(
            seed.ActorId, seed.TenantId, TenantStatus.Suspended,
            "Customer requested temporary security suspension.", "corr-suspend");
        Assert.True(suspended.Success);
        Assert.Equal(TenantStatus.Suspended, suspended.Status);

        var reactivated = await service.SetStatusAsync(
            seed.ActorId, seed.TenantId, TenantStatus.Active,
            "Payment and account verification completed.", "corr-reactivate");
        Assert.True(reactivated.Success);
        Assert.Equal(TenantStatus.Active, reactivated.Status);

        await using var db = factory.CreateDbContext();
        var tenant = await db.Tenants.SingleAsync(item => item.TenantId == seed.TenantId);
        Assert.Equal(TenantStatus.Active, tenant.Status);
        var events = await db.TenantAuditEvents
            .Where(item => item.TenantId == seed.TenantId)
            .OrderBy(item => item.EventType)
            .ToListAsync();
        Assert.Equal(2, events.Count);
        Assert.Contains(events, item => item.EventType == "Tenant.Suspended"
            && item.CorrelationId == "corr-suspend"
            && item.SafeDetailsJson!.Contains("Customer requested temporary security suspension."));
        Assert.Contains(events, item => item.EventType == "Tenant.Reactivated"
            && item.CorrelationId == "corr-reactivate");
    }

    [Fact]
    public async Task Non_platform_actor_cannot_change_tenant_status()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory, platformAdmin: false);

        var result = await CreateService(factory).SetStatusAsync(
            seed.ActorId, seed.TenantId, TenantStatus.Suspended,
            "Valid operational reason for suspension.", "corr-denied");

        Assert.False(result.Success);
        Assert.Equal("PlatformSuperAdminRequired", result.Error);
        await using var db = factory.CreateDbContext();
        Assert.Equal(TenantStatus.Active,
            (await db.Tenants.SingleAsync(item => item.TenantId == seed.TenantId)).Status);
        Assert.Empty(await db.TenantAuditEvents.ToListAsync());
    }

    [Fact]
    public async Task Missing_reason_and_archived_tenant_are_rejected_without_audit()
    {
        var factory = new Factory();
        var seed = await SeedAsync(factory);
        var service = CreateService(factory);

        var missingReason = await service.SetStatusAsync(
            seed.ActorId, seed.TenantId, TenantStatus.Suspended, "short", "corr-short");
        Assert.False(missingReason.Success);
        Assert.Equal("ReasonRequired", missingReason.Error);

        await using (var db = factory.CreateDbContext())
        {
            var tenant = await db.Tenants.SingleAsync(item => item.TenantId == seed.TenantId);
            tenant.Status = TenantStatus.Archived;
            await db.SaveChangesAsync();
        }

        var archived = await service.SetStatusAsync(
            seed.ActorId, seed.TenantId, TenantStatus.Active,
            "Attempt to reactivate archived tenant.", "corr-archived");
        Assert.False(archived.Success);
        Assert.Equal("TenantArchived", archived.Error);

        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.TenantAuditEvents.ToListAsync());
    }
}
