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
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class PlanFeatureAuthorizationFilterTests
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

    private static AuthorizationFilterContext Context(ClaimsPrincipal user)
    {
        var http = new DefaultHttpContext { User = user };
        var action = new ActionContext(http, new RouteData(), new ActionDescriptor(), new Microsoft.AspNetCore.Mvc.ModelBinding.ModelStateDictionary());
        return new AuthorizationFilterContext(action, new List<IFilterMetadata>());
    }

    [Fact]
    public async Task Assigned_building_without_tenant_claim_is_forbidden()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            // Tenant assignment is deliberately present without a tenant claim in the request.
            db.Buildings.Add(new BuildingEntity
            {
                Id = "tenant-building", BuildingNumber = "1", Name = "Tenant",
                DataVersion = "1", TenantId = Guid.NewGuid()
            });
            await db.SaveChangesAsync();
        }

        var filter = new PlanFeatureAuthorizationFilter(
            "maintenance", new TenantFeatureEntitlementService(factory), factory);
        var context = Context(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "tenant-building"), new Claim(ClaimTypes.Role, "admin")
        }, "test")));

        await filter.OnAuthorizationAsync(context);

        Assert.IsType<ForbidResult>(context.Result);
    }

    [Fact]
    public async Task Unassigned_legacy_building_is_not_blocked_by_saas_plan_gate()
    {
        var factory = new Factory();
        await using (var db = factory.CreateDbContext())
        {
            db.Buildings.Add(new BuildingEntity { Id = "legacy-building", BuildingNumber = "2", Name = "Legacy", DataVersion = "1" });
            await db.SaveChangesAsync();
        }

        var filter = new PlanFeatureAuthorizationFilter(
            "maintenance", new TenantFeatureEntitlementService(factory), factory);
        var context = Context(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim("buildingId", "legacy-building"), new Claim(ClaimTypes.Role, "admin")
        }, "test")));

        await filter.OnAuthorizationAsync(context);

        Assert.Null(context.Result);
    }

    [Fact]
    public async Task Platform_superadmin_without_building_scope_keeps_platform_access()
    {
        var factory = new Factory();
        var filter = new PlanFeatureAuthorizationFilter(
            "maintenance", new TenantFeatureEntitlementService(factory), factory);
        var context = Context(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(ClaimTypes.Role, "superadmin")
        }, "test")));

        await filter.OnAuthorizationAsync(context);

        Assert.Null(context.Result);
    }
}
