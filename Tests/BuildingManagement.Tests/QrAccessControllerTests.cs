using System.Security.Claims;
using BuildingManagementMvc;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers QrAccessController: missing, forged, expired and already-used QR capabilities
/// must be denied, GET must never consume a token, and a fully authorized resident is
/// signed in and redirected to the resident home.
/// </summary>
public sealed class QrAccessControllerTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private const string SecretKey = "0123456789abcdef0123456789abcdef";

    private readonly DbContextOptions<AppDbContext> _options;
    private readonly QrAuthService _qrAuth;

    public QrAccessControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("qr-access-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _qrAuth = new QrAuthService(Configuration(SecretKey));
    }

    // ------------------------------------------------------------------
    // Enter (GET) - never consumes the token
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-token")]
    public void Enter_WithAMissingOrMalformedToken_ShowsAccessDenied(string? token)
    {
        var controller = CreateController();

        var result = controller.Enter(token!);

        var view = AssertView(result, "AccessDenied");
        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
        Assert.Equal("no-store, no-cache, max-age=0", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", controller.Response.Headers.Pragma.ToString());
    }

    [Fact]
    public void Enter_WithATokenSignedByAnotherKey_ShowsAccessDenied()
    {
        var otherAuth = new QrAuthService(Configuration("fedcba9876543210fedcba9876543210"));
        var (token, _, _) = otherAuth.GenerateAccessToken(BuildingId, ApartmentId, 15, false, "test");

        var view = AssertView(CreateController().Enter(token), "AccessDenied");

        Assert.Equal(Loc.T("The_Link_Is_Invalid"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public void Enter_WithAnExpiredToken_ShowsAccessDenied()
    {
        var (token, _, _) = _qrAuth.GenerateAccessToken(BuildingId, ApartmentId, -1, false, "test");

        var view = AssertView(CreateController().Enter(token), "AccessDenied");

        Assert.Equal(Loc.T("The_Link_Has_Expired"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Enter_WithAValidToken_ShowsConfirmationWithoutConsumingTheToken()
    {
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(CreateController().Enter(token), "AccessConfirm");

        Assert.Equal(token, Assert.IsType<string>(view.ViewData["Token"]));
        await using var db = new AppDbContext(_options);
        Assert.Empty(await db.QrCapabilityUses.ToListAsync());
    }

    // ------------------------------------------------------------------
    // Confirm - token validation
    // ------------------------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-token")]
    public async Task Confirm_WithAMissingOrMalformedToken_ShowsAccessDenied(string? token)
    {
        var view = AssertView(await CreateController().Confirm(token!), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WithAValidTokenThatWasNeverIssued_ShowsAccessDenied()
    {
        var (token, _) = CreateToken();

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("The_Link_Is_Invalid"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WhenTheStoredCapabilityHasExpired_ShowsAccessDenied()
    {
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);
        await UpdateCapabilityAsync(capability => capability.ExpiresAtUtc = DateTime.UtcNow.AddMinutes(-1));

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("The_Link_Has_Expired"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WhenTheSingleUseCapabilityWasAlreadyConsumed_ShowsAccessDenied()
    {
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);
        await using (var db = new AppDbContext(_options))
        {
            var capability = await db.QrCapabilities.SingleAsync();
            db.QrCapabilityUses.Add(new QrCapabilityUseEntity
            {
                UseId = Guid.NewGuid(),
                CapabilityId = capability.CapabilityId,
                UsedAtUtc = DateTime.UtcNow,
                UseReference = "test",
                Outcome = 1
            });
            await db.SaveChangesAsync();
        }

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("This_Link_Has_Already_Been_Used"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WhenTheStoredCapabilityWasRevoked_ShowsAccessDenied()
    {
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);
        await UpdateCapabilityAsync(capability => capability.RevokedAtUtc = DateTime.UtcNow);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    // ------------------------------------------------------------------
    // Confirm - target apartment
    // ------------------------------------------------------------------

    [Fact]
    public async Task Confirm_WhenTheTargetApartmentNoLongerExists_ShowsAccessDenied()
    {
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Determine_The_Apartment"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WhenTheTargetApartmentIsClosed_ShowsAccessDenied()
    {
        await SeedBuildingAsync(apartmentActive: false);
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Determine_The_Apartment"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    // ------------------------------------------------------------------
    // Confirm - resident identity
    // ------------------------------------------------------------------

    [Fact]
    public async Task Confirm_WhenTheApartmentHasNoPrimaryResidentAccount_ShowsAccessDenied()
    {
        await SeedBuildingAsync();
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    [Fact]
    public async Task Confirm_WhenTheResidentMustChangePin_ShowsAccessDenied()
    {
        await SeedBuildingAsync();
        await SeedResidentAsync(mustChangePin: true);
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    // ------------------------------------------------------------------
    // Confirm - tenant context
    // ------------------------------------------------------------------

    [Fact]
    public async Task Confirm_WhenTheResidentHasNoActiveTenantMembership_ShowsAccessDenied()
    {
        await SeedBuildingAsync(Guid.NewGuid());
        await SeedResidentAsync();
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);

        var view = AssertView(await CreateController().Confirm(token), "AccessDenied");

        Assert.Equal(Loc.T("Could_Not_Log_In_With_This"), Assert.IsType<string>(view.ViewData["Error"]));
    }

    // ------------------------------------------------------------------
    // Confirm - success
    // ------------------------------------------------------------------

    [Fact]
    public async Task Confirm_WithAnActiveTokenResidentAndTenant_SignsInAndRedirectsToResidentHome()
    {
        var tenantId = Guid.NewGuid();
        await SeedBuildingAsync(tenantId);
        var accountId = await SeedResidentAsync();
        await SeedTenantAsync(tenantId, accountId);
        var (token, payload) = CreateToken();
        await SaveTokenAsync(payload);
        var authentication = new CapturingAuthenticationService();
        var controller = CreateController(authentication);
        controller.HttpContext.Session.SetString("role-context", "stale");

        var result = await controller.Confirm(token);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);

        Assert.Equal(CookieAuthenticationDefaults.AuthenticationScheme, authentication.Scheme);
        var principal = Assert.IsType<ClaimsPrincipal>(authentication.Principal);
        Assert.Equal(accountId.ToString("D"), principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("Resident One", principal.FindFirstValue(ClaimTypes.Name));
        Assert.Equal("resident", principal.FindFirstValue(ClaimTypes.Role));
        Assert.Equal("true", principal.FindFirstValue("targetIdentityAccount"));
        Assert.False(string.IsNullOrWhiteSpace(principal.FindFirstValue("securityStamp")));
        Assert.Equal(BuildingId, principal.FindFirstValue("buildingId"));
        Assert.Equal(ApartmentId, principal.FindFirstValue("apartmentId"));
        Assert.Equal("101", principal.FindFirstValue("apartmentNumber"));
        Assert.Equal(tenantId.ToString("D"), principal.FindFirstValue("tenant_id"));
        Assert.All(AdminPermissions.ResidentBasic, permission =>
            Assert.Contains(principal.Claims, claim => claim.Type == "perm" && claim.Value == permission));

        Assert.Empty(controller.HttpContext.Session.Keys);
        await using var db = new AppDbContext(_options);
        Assert.Equal(1, await db.QrCapabilityUses.CountAsync());
    }

    // ------------------------------------------------------------------
    // Harness
    // ------------------------------------------------------------------

    private static ViewResult AssertView(IActionResult result, string viewName)
    {
        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(viewName, view.ViewName);
        return view;
    }

    private static IConfiguration Configuration(string key) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Qr:SecretKey"] = key })
            .Build();

    private QrAccessController CreateController(CapturingAuthenticationService? authentication = null)
    {
        var factory = new TestDbContextFactory(_options);
        var controller = new QrAccessController(
            _qrAuth,
            new QrTokenStoreService(factory, NullLogger<QrTokenStoreService>.Instance),
            new TargetQrService(factory),
            new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance));

        var httpContext = new DefaultHttpContext();
        httpContext.Features.Set<ISessionFeature>(new SessionFeature { Session = new TestSession() });
        httpContext.RequestServices = new ServiceCollection()
            .AddSingleton<IAuthenticationService>(authentication ?? new CapturingAuthenticationService())
            .BuildServiceProvider();
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(
            httpContext, new Mock<ITempDataProvider>().Object);
        controller.Url = new Mock<IUrlHelper>().Object;
        return controller;
    }

    private (string Token, AccessTokenPayload Payload) CreateToken(
        string buildingId = BuildingId, string apartmentId = ApartmentId,
        int minutes = 15, bool oneTime = true)
    {
        var (token, payload, _) = _qrAuth.GenerateAccessToken(
            buildingId, apartmentId, minutes, oneTime, "test");
        return (token, payload);
    }

    private async Task SaveTokenAsync(AccessTokenPayload payload)
    {
        var store = new QrTokenStoreService(
            new TestDbContextFactory(_options), NullLogger<QrTokenStoreService>.Instance);
        Assert.True(await store.SaveTokenAsync(payload));
    }

    private async Task UpdateCapabilityAsync(Action<QrCapabilityEntity> update)
    {
        await using var db = new AppDbContext(_options);
        var capability = await db.QrCapabilities.SingleAsync();
        update(capability);
        await db.SaveChangesAsync();
    }

    private async Task SeedBuildingAsync(Guid? tenantId = null, bool apartmentActive = true)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId,
            Name = "Tower",
            BuildingNumber = "1",
            TenantId = tenantId
        });
        db.Floors.Add(new FloorEntity
        {
            BuildingId = BuildingId,
            Id = "floor-1",
            Label = "Ground",
            SortOrder = 0
        });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId,
            Id = ApartmentId,
            Number = 101,
            Owner = "Owner",
            Phone = "+201000000001",
            FloorId = "floor-1",
            IsClosed = !apartmentActive,
            IsDisabled = !apartmentActive
        });
        await db.SaveChangesAsync();
    }

    private async Task<Guid> SeedResidentAsync(bool mustChangePin = false)
    {
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId,
            DisplayName = "Resident One",
            PrimaryPhone = "+201000000001",
            IsArchived = false,
            CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId,
            PersonId = personId,
            AccountStatus = 1,
            MustChangePin = mustChangePin,
            SecurityStamp = Guid.NewGuid().ToString("N"),
            CreatedAtUtc = now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "resident",
            DisplayName = "Resident",
            IsActive = true
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = "resident",
            ScopeType = 2,
            ScopeBuildingId = BuildingId,
            ScopeApartmentId = ApartmentId,
            ValidFromUtc = now.AddMinutes(-1),
            GrantedAtUtc = now.AddMinutes(-1)
        });
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = BuildingId,
            ApartmentId = ApartmentId,
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = true,
            ValidFromUtc = now.AddDays(-1),
            RecordedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
        return accountId;
    }

    private async Task SeedTenantAsync(Guid tenantId, Guid accountId)
    {
        var now = DateTime.UtcNow;
        await using var db = new AppDbContext(_options);
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "TENANT-" + tenantId.ToString("N")[..8],
            Name = "Tenant",
            Status = TenantStatus.Active,
            CreatedAtUtc = now
        });
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(),
            TenantId = tenantId,
            AccountId = accountId,
            Role = TenantMembershipRole.Owner,
            Status = TenantMembershipStatus.Active,
            CreatedAtUtc = now,
            JoinedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    private sealed class CapturingAuthenticationService : IAuthenticationService
    {
        public string? Scheme { get; private set; }
        public ClaimsPrincipal? Principal { get; private set; }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) =>
            Task.FromResult(AuthenticateResult.NoResult());

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;

        public Task SignInAsync(
            HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
        {
            Scheme = scheme;
            Principal = principal;
            return Task.CompletedTask;
        }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) =>
            Task.CompletedTask;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }

    private sealed class SessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = null!;
    }

    private sealed class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = new(StringComparer.Ordinal);

        public bool IsAvailable => true;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public IEnumerable<string> Keys => _values.Keys;

        public void Clear() => _values.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _values.Remove(key);
        public void Set(string key, byte[] value) => _values[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _values.TryGetValue(key, out value!);
    }
}
