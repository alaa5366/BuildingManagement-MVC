using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// In-memory harness for the S20 coverage tests of AccountController's MFA,
/// quick-access and lookup actions. Real services run against a private in-memory
/// database and cookie authentication is replaced by a mock.
/// </summary>
internal sealed class AccountControllerHarnessCoverageS20
{
    internal const string BuildingId = "building-1";
    internal const string FloorId = "floor-1";
    internal const string ApartmentId = "apt-1";
    internal const string SecretKey = "0123456789abcdef0123456789abcdef";

    internal AccountControllerHarnessCoverageS20()
    {
        Options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("account-s20-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        Factory = new TestDbContextFactoryCoverageS20(Options);
        Configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = SecretKey,
                ["Qr:SecretKey"] = SecretKey
            })
            .Build();
        var configuration = Configuration;
        Buildings = new BuildingsService(
            new BuildingSqlStore(Factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        Throttle = new LoginThrottle(new MemoryCache(new MemoryCacheOptions()));
        TwoFactor = new TwoFactorService(
            Factory, new AesEncryptionService(configuration), NullLogger<TwoFactorService>.Instance);
        QrSecurity = new QrSecurityService(Factory, configuration, NullLogger<QrSecurityService>.Instance);
        TargetQr = new TargetQrService(Factory);
        IdentityAuth = new IdentityAccountAuthenticationService(
            Factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance);
        Settings = new SettingsService(
            Factory, new Mock<IAuditLogger>().Object, Buildings,
            new AesEncryptionService(configuration), new BcryptPasswordHasher(),
            NullLogger<SettingsService>.Instance);
        RoleContexts = new RoleContextSelectionService(Buildings);
        Authentication
            .Setup(a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()))
            .Returns(Task.CompletedTask);
        Authentication
            .Setup(a => a.SignOutAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<AuthenticationProperties?>()))
            .Returns(Task.CompletedTask);
    }

    internal DbContextOptions<AppDbContext> Options { get; }
    internal TestDbContextFactoryCoverageS20 Factory { get; }
    internal IConfiguration Configuration { get; }
    internal BuildingsService Buildings { get; }
    internal LoginThrottle Throttle { get; }
    internal TwoFactorService TwoFactor { get; }
    internal QrSecurityService QrSecurity { get; }
    internal TargetQrService TargetQr { get; }
    internal IdentityAccountAuthenticationService IdentityAuth { get; }
    internal SettingsService Settings { get; }
    internal RoleContextSelectionService RoleContexts { get; }
    internal Mock<IAuthenticationService> Authentication { get; } = new();

    internal AccountController CreateController(ClaimsPrincipal? user = null, SettingsService? settings = null)
    {
        var controller = new AccountController(
            IdentityAuth, Buildings, Throttle, TwoFactor, new QrGeneratorService(),
            TargetQr, settings ?? Settings, RoleContexts, NullLogger<AccountController>.Instance);
        var httpContext = new DefaultHttpContext
        {
            User = user ?? new ClaimsPrincipal(new ClaimsIdentity()),
            RequestServices = new ServiceCollection()
                .AddSingleton(Authentication.Object)
                .BuildServiceProvider()
        };
        httpContext.Features.Set<ISessionFeature>(
            new SessionFeatureCoverageS20 { Session = new TestSessionCoverageS20() });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        var url = new Mock<IUrlHelper>();
        url.Setup(u => u.Action(It.IsAny<UrlActionContext>())).Returns("http://test.local/");
        controller.Url = url.Object;
        return controller;
    }

    internal SettingsService CreateSettingsService(IDbContextFactory<AppDbContext> factory) =>
        new(factory, new Mock<IAuditLogger>().Object, Buildings,
            new AesEncryptionService(Configuration), new BcryptPasswordHasher(),
            NullLogger<SettingsService>.Instance);

    internal static ClaimsPrincipal Principal(
        string? role = null, Guid? accountId = null, string? email = null, bool impersonated = false)
    {
        var claims = new List<Claim>();
        if (role is not null) claims.Add(new Claim(ClaimTypes.Role, role));
        if (accountId is not null) claims.Add(new Claim(ClaimTypes.NameIdentifier, accountId.Value.ToString("D")));
        if (email is not null) claims.Add(new Claim(ClaimTypes.Email, email));
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var authenticated = role is not null || accountId is not null;
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticated ? "TestAuth" : null));
    }

    internal async Task<Guid> SeedTenantAsync()
    {
        var tenantId = Guid.NewGuid();
        await using var db = Factory.CreateDbContext();
        db.Tenants.Add(new TenantEntity
        {
            TenantId = tenantId,
            TenantKey = "T-" + tenantId.ToString("N")[..8],
            Name = "Tenant",
            Status = TenantStatus.Active,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
        return tenantId;
    }

    internal async Task SeedBuildingAsync(Guid? tenantId = null)
    {
        await using var db = Factory.CreateDbContext();
        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId, Name = "Tower", BuildingNumber = "1", TenantId = tenantId
        });
        db.Floors.Add(new FloorEntity
        {
            BuildingId = BuildingId, Id = FloorId, Label = "Ground", SortOrder = 1
        });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, FloorId = FloorId, Number = 101,
            Owner = "Owner", Phone = "+201000000001"
        });
        await db.SaveChangesAsync();
    }

    internal async Task<SeededAccountCoverageS20> SeedAccountAsync(
        string roleKey,
        string? scopeBuildingId = null,
        string? scopeApartmentId = null,
        bool mustChangePin = false,
        string? phone = "+201000000001",
        string? email = null)
    {
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var stamp = Guid.NewGuid().ToString("N");
        var now = DateTime.UtcNow;
        await using var db = Factory.CreateDbContext();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = roleKey + " user", PrimaryPhone = phone,
            IsArchived = false, CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            MustChangePin = mustChangePin, NormalizedEmail = email?.ToUpperInvariant(),
            SecurityStamp = stamp, CreatedAtUtc = now
        });
        if (!await db.RoleDefinitions.AnyAsync(role => role.RoleKey == roleKey))
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = roleKey, DisplayName = roleKey, IsActive = true
            });
        }
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = accountId,
            RoleKey = roleKey,
            ScopeType = scopeBuildingId is null ? (byte)0 : (byte)(scopeApartmentId is null ? 1 : 2),
            ScopeBuildingId = scopeBuildingId,
            ScopeApartmentId = scopeApartmentId,
            ValidFromUtc = now.AddDays(-1),
            GrantedAtUtc = now.AddDays(-1)
        });
        await db.SaveChangesAsync();
        return new SeededAccountCoverageS20(accountId, personId, stamp);
    }

    internal async Task SeedOccupancyAsync(Guid personId, bool isPrimary = true)
    {
        await using var db = Factory.CreateDbContext();
        db.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
        {
            OccupancyId = Guid.NewGuid(),
            BuildingId = BuildingId,
            ApartmentId = ApartmentId,
            PersonId = personId,
            OccupancyType = 1,
            IsPrimary = isPrimary,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            RecordedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    internal async Task SeedPinCredentialAsync(Guid accountId, string pin)
    {
        await using var db = Factory.CreateDbContext();
        db.UserCredentials.Add(new UserCredentialEntity
        {
            CredentialId = Guid.NewGuid(),
            AccountId = accountId,
            CredentialType = 0,
            CredentialHash = new BcryptPasswordHasher().HashPin(pin),
            HashAlgorithm = "BCrypt.Net-Next",
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    internal async Task SeedTenantMembershipAsync(
        Guid tenantId,
        Guid accountId,
        TenantMembershipRole role = TenantMembershipRole.Owner,
        TenantMembershipStatus status = TenantMembershipStatus.Active)
    {
        await using var db = Factory.CreateDbContext();
        db.TenantMemberships.Add(new TenantMembershipEntity
        {
            MembershipId = Guid.NewGuid(),
            TenantId = tenantId,
            AccountId = accountId,
            Role = role,
            Status = status,
            CreatedAtUtc = DateTime.UtcNow,
            JoinedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    internal async Task<string> EnableMfaAsync(Guid accountId)
    {
        var secret = TwoFactorService.CreateSecret();
        var codes = await TwoFactor.EnableAsync(
            accountId.ToString("D"), secret, TotpAuthenticator.GenerateCode(secret, DateTimeOffset.UtcNow));
        Assert.NotNull(codes);
        return secret;
    }

    internal static string NextStepCode(string secret) =>
        TotpAuthenticator.GenerateCode(secret, DateTimeOffset.FromUnixTimeSeconds(
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() / 30 + 1) * 30));

    internal static string PendingJson(
        AuthResult result,
        string? throttleKey = null,
        DateTimeOffset? expiresAt = null,
        bool requiresEnrollment = false) =>
        JsonSerializer.Serialize(new
        {
            Result = result,
            ThrottleKey = throttleKey,
            ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5),
            RequiresEnrollment = requiresEnrollment
        });

    internal string CreateQuickToken(
        string purpose = "login",
        string buildingId = BuildingId,
        string apartmentId = ApartmentId,
        int maxUses = 1,
        bool oneTime = true) =>
        QrSecurity.GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = buildingId,
            AptId = apartmentId,
            AptNumber = 101,
            Purpose = purpose,
            MaxUses = maxUses,
            OneTime = oneTime,
            Validity = TimeSpan.FromMinutes(5)
        });
}

/// <summary>Identifiers captured when a person, account and role assignment are seeded.</summary>
internal sealed record SeededAccountCoverageS20(Guid AccountId, Guid PersonId, string SecurityStamp);

/// <summary>Creates a fresh <see cref="AppDbContext"/> over the shared in-memory options.</summary>
internal sealed class TestDbContextFactoryCoverageS20(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);

    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
        => Task.FromResult(CreateDbContext());
}

/// <summary>Exposes an <see cref="ISession"/> through the HTTP context feature collection.</summary>
internal sealed class SessionFeatureCoverageS20 : ISessionFeature
{
    public ISession Session { get; set; } = null!;
}

/// <summary>Dictionary-backed session for controller unit tests.</summary>
internal sealed class TestSessionCoverageS20 : ISession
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
