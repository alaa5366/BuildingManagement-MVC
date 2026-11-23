using System.Security.Claims;
using BuildingManagementMvc.Attributes;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.SqlServerIntegration;

/// <summary>SQL Server-only tenant ownership and cross-context concurrency checks.</summary>
[Trait("Category", "SqlServerIntegration")]
public sealed class SqlServerTenantIsolationIntegrationTests
{
    private sealed class SqlServerContextFactory : IDbContextFactory<AppDbContext>
    {
        private readonly DbContextOptions<AppDbContext> _options;

        public SqlServerContextFactory(string connectionString)
        {
            _options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlServer(connectionString, options => options.CommandTimeout(60))
                .Options;
        }

        public AppDbContext CreateDbContext() => new(_options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(CreateDbContext());
    }

    private static SqlServerContextFactory CreateFactory()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Set BM_SQLSERVER_TEST_CONNECTION to an approved local QA database.");
        return new SqlServerContextFactory(connectionString);
    }

    private static AuthorizationFilterContext CreateFilterContext(ClaimsPrincipal user)
    {
        var http = new DefaultHttpContext { User = user };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor(),
            new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
        return new AuthorizationFilterContext(action, new List<IFilterMetadata>());
    }

    [SqlServerFact]
    public async Task SqlServer_rowversion_rejects_a_stale_update_from_a_second_context()
    {
        var factory = CreateFactory();
        var buildingId = $"qa-rowversion-{Guid.NewGuid():N}";
        try
        {
            await using (var seed = await factory.CreateDbContextAsync())
            {
                seed.Buildings.Add(new BuildingEntity
                {
                    Id = buildingId,
                    BuildingNumber = $"QA-RV-{Guid.NewGuid():N}",
                    Name = "SQL Server rowversion fixture",
                    DataVersion = "1"
                });
                await seed.SaveChangesAsync();
            }

            await using var first = await factory.CreateDbContextAsync();
            await using var second = await factory.CreateDbContextAsync();
            var firstCopy = await first.Buildings.SingleAsync(item => item.Id == buildingId);
            var staleCopy = await second.Buildings.SingleAsync(item => item.Id == buildingId);

            firstCopy.Name = "First context committed";
            await first.SaveChangesAsync();

            staleCopy.Name = "Stale second context must fail";
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => second.SaveChangesAsync());

            await using var verify = await factory.CreateDbContextAsync();
            Assert.Equal("First context committed",
                await verify.Buildings.Where(item => item.Id == buildingId).Select(item => item.Name).SingleAsync());
        }
        finally
        {
            await using var cleanup = await factory.CreateDbContextAsync();
            var fixture = await cleanup.Buildings.SingleOrDefaultAsync(item => item.Id == buildingId);
            if (fixture is not null)
            {
                cleanup.Buildings.Remove(fixture);
                await cleanup.SaveChangesAsync();
            }
        }
    }

    [SqlServerFact]
    public async Task SqlServer_feature_filter_rejects_a_tenant_claim_for_another_tenants_building()
    {
        var factory = CreateFactory();
        var buildingId = $"qa-tenant-scope-{Guid.NewGuid():N}";
        var owningTenantId = Guid.NewGuid();
        var claimedTenantId = Guid.NewGuid();
        try
        {
            await using (var seed = await factory.CreateDbContextAsync())
            {
                seed.Tenants.Add(new TenantEntity
                {
                    TenantId = owningTenantId,
                    TenantKey = "QA-" + Guid.NewGuid().ToString("N")[..12],
                    Name = "SQL tenant ownership fixture",
                    Status = TenantStatus.Active,
                    CreatedAtUtc = DateTime.UtcNow
                });
                seed.Buildings.Add(new BuildingEntity
                {
                    Id = buildingId,
                    BuildingNumber = $"QA-TN-{Guid.NewGuid():N}",
                    Name = "Tenant ownership fixture",
                    DataVersion = "1",
                    TenantId = owningTenantId
                });
                await seed.SaveChangesAsync();
            }

            var filter = new PlanFeatureAuthorizationFilter(
                "maintenance", new TenantFeatureEntitlementService(factory), factory);
            var context = CreateFilterContext(new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim("buildingId", buildingId),
                new Claim("tenant_id", claimedTenantId.ToString("D")),
                new Claim(ClaimTypes.Role, "admin")
            }, "sql-server-integration")));

            await filter.OnAuthorizationAsync(context);

            Assert.IsType<ForbidResult>(context.Result);
        }
        finally
        {
            await using var cleanup = await factory.CreateDbContextAsync();
            var building = await cleanup.Buildings.SingleOrDefaultAsync(item => item.Id == buildingId);
            if (building is not null) cleanup.Buildings.Remove(building);
            var tenant = await cleanup.Tenants.SingleOrDefaultAsync(item => item.TenantId == owningTenantId);
            if (tenant is not null) cleanup.Tenants.Remove(tenant);
            await cleanup.SaveChangesAsync();
        }
    }
}
