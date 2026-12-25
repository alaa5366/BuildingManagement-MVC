using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.Startup;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the <c>OnValidatePrincipal</c> cookie event wired by <see cref="AuthenticationSetup"/>:
/// accepting a still-valid session, rejecting revoked ones, refreshing changed admin permissions,
/// and rejecting the session when revalidation itself fails.
/// </summary>
public sealed class StartupAuthenticationEventsCoverageS25
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private sealed class ThrowingMemoryCache : IMemoryCache
    {
        public bool TryGetValue(object key, out object? value) =>
            throw new InvalidOperationException("Synthetic cache failure.");
        public ICacheEntry CreateEntry(object key) => throw new NotSupportedException();
        public void Remove(object key) => throw new NotSupportedException();
        public void Dispose() { }
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("startup-auth-events-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static WebApplication CreateApp(
        DbContextOptions<AppDbContext> options, Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(new TestContextFactory(options));
        builder.Services.AddSingleton<IMemoryCache>(new MemoryCache(new MemoryCacheOptions()));
        builder.Services.AddSingleton<ILogger<SessionRevalidator>>(NullLogger<SessionRevalidator>.Instance);
        builder.Services.AddSingleton<SessionRevalidator>();
        configure?.Invoke(builder.Services);
        AuthenticationSetup.AddCookieAuthentication(builder, CookieSecurePolicy.SameAsRequest);
        return builder.Build();
    }

    private static CookieAuthenticationOptions CookieOptions(WebApplication app) =>
        app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);

    private static CookieValidatePrincipalContext ValidateContext(
        IServiceProvider requestServices, CookieAuthenticationOptions options, ClaimsPrincipal principal)
    {
        var httpContext = new DefaultHttpContext { RequestServices = requestServices };
        httpContext.Response.Body = new MemoryStream();
        var scheme = new AuthenticationScheme(
            CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(principal, new AuthenticationProperties(), scheme.Name);
        return new CookieValidatePrincipalContext(httpContext, scheme, options, ticket);
    }

    private static ClaimsPrincipal Principal(params Claim[] claims) => new(new ClaimsIdentity(claims, "Test"));

    private static async Task SeedResidentAsync(DbContextOptions<AppDbContext> options, Guid accountId)
    {
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Resident", CreatedAtUtc = now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = "resident-stamp", CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsActive = true });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
            ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "a1",
            ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a1",
            PersonId = personId, OccupancyType = 1, IsPrimary = true,
            ValidFromUtc = now.AddDays(-1), RecordedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedAdminAsync(DbContextOptions<AppDbContext> options, Guid accountId)
    {
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Admin", CreatedAtUtc = now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = "admin-stamp", CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "building-admin", DisplayName = "Building Administrator", IsActive = true
        });
        db.RolePermissions.Add(new RolePermissionEntity
        {
            RoleKey = "building-admin", PermissionKey = "residents.manage", Effect = 1
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "building-admin",
            ScopeType = 1, ScopeBuildingId = "b1",
            ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
        });
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task OnValidatePrincipal_ValidResidentSession_IsAccepted()
    {
        var options = CreateOptions();
        var accountId = Guid.NewGuid();
        await SeedResidentAsync(options, accountId);
        using var app = CreateApp(options);
        using var requestScope = app.Services.CreateScope();
        var ctx = ValidateContext(requestScope.ServiceProvider, CookieOptions(app), Principal(
            new Claim("targetIdentityAccount", "true"),
            new Claim(ClaimTypes.Role, "resident"),
            new Claim(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new Claim("securityStamp", "resident-stamp"),
            new Claim("buildingId", "b1"),
            new Claim("apartmentId", "a1")));

        await CookieOptions(app).Events.OnValidatePrincipal(ctx);

        Assert.NotNull(ctx.Principal);
        Assert.False(ctx.ShouldRenew);
    }

    [Fact]
    public async Task OnValidatePrincipal_PrincipalWithoutTargetIdentityMarker_IsRejected()
    {
        var options = CreateOptions();
        using var app = CreateApp(options);
        using var requestScope = app.Services.CreateScope();
        var ctx = ValidateContext(requestScope.ServiceProvider, CookieOptions(app), Principal(
            new Claim(ClaimTypes.Role, "resident"),
            new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D"))));

        await CookieOptions(app).Events.OnValidatePrincipal(ctx);

        Assert.Null(ctx.Principal);
    }

    [Theory]
    [InlineData("legacy.permission", true)]
    [InlineData("residents.manage", false)]
    public async Task OnValidatePrincipal_AdminPermissionChanges_RenewOnlyWhenTheyDiffer(
        string currentPermission, bool expectRenew)
    {
        var options = CreateOptions();
        var accountId = Guid.NewGuid();
        await SeedAdminAsync(options, accountId);
        using var app = CreateApp(options);
        using var requestScope = app.Services.CreateScope();
        var ctx = ValidateContext(requestScope.ServiceProvider, CookieOptions(app), Principal(
            new Claim("targetIdentityAccount", "true"),
            new Claim(ClaimTypes.Role, "admin"),
            new Claim(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new Claim("securityStamp", "admin-stamp"),
            new Claim("buildingId", "b1"),
            new Claim("perm", currentPermission)));

        await CookieOptions(app).Events.OnValidatePrincipal(ctx);

        Assert.NotNull(ctx.Principal);
        Assert.Equal(expectRenew, ctx.ShouldRenew);
        if (expectRenew)
            Assert.Equal(new[] { "residents.manage" }, ctx.Principal!.FindAll("perm").Select(c => c.Value));
    }

    [Fact]
    public async Task OnValidatePrincipal_RevalidatorFailure_IsRejectedAndSignedOut()
    {
        var options = CreateOptions();
        var accountId = Guid.NewGuid();
        using var app = CreateApp(options, services => services.AddSingleton<IMemoryCache>(new ThrowingMemoryCache()));
        using var requestScope = app.Services.CreateScope();
        var ctx = ValidateContext(requestScope.ServiceProvider, CookieOptions(app), Principal(
            new Claim("impersonated", "true"),
            new Claim("impersonationActorUid", accountId.ToString("D")),
            new Claim("impersonatedBy", accountId.ToString("D")),
            new Claim("impersonationActorRole", "admin"),
            new Claim("impersonationActorPermissions", "[]"),
            new Claim("impersonationTargetBuildingId", "b1"),
            new Claim(ClaimTypes.Role, "admin")));

        await CookieOptions(app).Events.OnValidatePrincipal(ctx);

        Assert.Null(ctx.Principal);
    }
}
