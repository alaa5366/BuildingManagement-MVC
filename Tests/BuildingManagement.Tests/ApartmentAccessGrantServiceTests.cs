using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

public sealed class ApartmentAccessGrantServiceTests
{
    private const string BuildingId = "b1";
    private const string ApartmentId = "apt1";
    private static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);

    private readonly DbContextOptions<AppDbContext> _options;
    private readonly ApartmentAccessGrantService _service;

    public ApartmentAccessGrantServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactory(_options);
        var evaluatorContext = new AppDbContext(_options);
        var evaluator = new AuthorizationEvaluator(evaluatorContext, new DefaultAuthorizationPermissionCatalog());
        _service = new ApartmentAccessGrantService(factory, evaluator, new FixedTimeProvider(Now));
    }

    [Fact]
    public async Task GrantAsync_CreatesTheGrantAndItsAuditEvent()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();

        var grantId = await _service.GrantAsync(actor.Principal, new GrantApartmentAccessRequest(
            BuildingId, ApartmentId, resident, ApartmentAccessGrantType.Family,
            Now.AddDays(-1), null, "  family access  ", actor.AccountId));

        await using var db = new AppDbContext(_options);
        var grant = await db.ApartmentAccessGrants.SingleAsync();
        Assert.Equal(grantId, grant.GrantId);
        Assert.Equal(ApartmentAccessPermissionProfileCatalog.Family, grant.PermissionSetKey);
        Assert.Equal("family access", grant.Reason);
        Assert.Equal(actor.AccountId, grant.GrantedByAccountId);
        var audit = await db.AuditEvents.SingleAsync();
        Assert.Equal("apartment.access.granted", audit.EventType);
        Assert.Equal(grantId.ToString("D"), audit.ResourceReference);
    }

    [Fact]
    public async Task GrantAsync_RejectsInvalidRequests()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();
        GrantApartmentAccessRequest Request(
            string building = BuildingId, Guid? person = null,
            ApartmentAccessGrantType type = ApartmentAccessGrantType.Family,
            DateTime? from = null, DateTime? to = null, string reason = "valid reason") =>
            new(building, ApartmentId, person ?? resident, type, from ?? Now.AddDays(-1), to,
                reason, actor.AccountId);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(building: "")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(person: Guid.Empty)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(type: (ApartmentAccessGrantType)99)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(from: new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Local))));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(from: Now, to: Now)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(type: ApartmentAccessGrantType.Emergency)));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(reason: " ")));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _service.GrantAsync(actor.Principal, Request(reason: new string('r', 501))));
    }

    [Fact]
    public async Task GrantAsync_RequiresAMatchingAuthenticatedActor()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();
        var request = new GrantApartmentAccessRequest(BuildingId, ApartmentId, resident,
            ApartmentAccessGrantType.Family, Now.AddDays(-1), null, "reason", actor.AccountId);
        var anonymous = new ClaimsPrincipal(new ClaimsIdentity());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.GrantAsync(anonymous, request));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _service.GrantAsync(Principal(Guid.NewGuid(), "stamp"), request));
    }

    [Fact]
    public async Task GrantAsync_RequiresTheCurrentPermissionGrant()
    {
        var actor = await SeedActorAsync(grantPermission: false);
        var resident = await SeedResidentAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.GrantAsync(
            actor.Principal, new GrantApartmentAccessRequest(BuildingId, ApartmentId, resident,
                ApartmentAccessGrantType.Family, Now.AddDays(-1), null, "reason", actor.AccountId)));
    }

    [Fact]
    public async Task GrantAsync_RejectsMissingPerson()
    {
        var actor = await SeedActorAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GrantAsync(
            actor.Principal, new GrantApartmentAccessRequest(BuildingId, ApartmentId, Guid.NewGuid(),
                ApartmentAccessGrantType.Family, Now.AddDays(-1), null, "reason", actor.AccountId)));
    }

    [Fact]
    public async Task GrantAsync_RejectsArchivedPersons()
    {
        var actor = await SeedActorAsync();
        var archived = await SeedResidentAsync(archived: true);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.GrantAsync(
            actor.Principal, new GrantApartmentAccessRequest(BuildingId, ApartmentId, archived,
                ApartmentAccessGrantType.Family, Now.AddDays(-1), null, "reason", actor.AccountId)));
    }

    [Fact]
    public async Task RevokeAsync_RevokesTheGrantAndRecordsTheReason()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();
        var grantId = await _service.GrantAsync(actor.Principal, new GrantApartmentAccessRequest(
            BuildingId, ApartmentId, resident, ApartmentAccessGrantType.Family,
            Now.AddDays(-1), null, "family access", actor.AccountId));

        await _service.RevokeAsync(actor.Principal, new RevokeApartmentAccessRequest(
            grantId, actor.AccountId, "  no longer needed  "));

        await using var db = new AppDbContext(_options);
        var grant = await db.ApartmentAccessGrants.SingleAsync();
        Assert.Equal(Now, grant.RevokedAtUtc);
        Assert.Equal(actor.AccountId, grant.RevokedByAccountId);
        var revokedEvent = await db.AuditEvents.SingleAsync(item => item.EventType == "apartment.access.revoked");
        Assert.Contains("no longer needed", revokedEvent.SafeDetailsJson);
    }

    [Fact]
    public async Task RevokeAsync_RejectsInvalidRequests()
    {
        var actor = await SeedActorAsync();
        var request = new RevokeApartmentAccessRequest(Guid.NewGuid(), actor.AccountId, "valid reason");

        await Assert.ThrowsAsync<ArgumentException>(() => _service.RevokeAsync(
            actor.Principal, request with { GrantId = Guid.Empty }));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RevokeAsync(
            actor.Principal, request with { RevokedByAccountId = Guid.Empty }));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RevokeAsync(
            actor.Principal, request with { Reason = " " }));
        await Assert.ThrowsAsync<ArgumentException>(() => _service.RevokeAsync(
            actor.Principal, request with { Reason = new string('r', 501) }));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.RevokeAsync(
            Principal(Guid.NewGuid(), "stamp"), request));
    }

    [Fact]
    public async Task RevokeAsync_RejectsUnknownAlreadyRevokedOrUnauthorizedGrants()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();
        var grantId = await _service.GrantAsync(actor.Principal, new GrantApartmentAccessRequest(
            BuildingId, ApartmentId, resident, ApartmentAccessGrantType.Family,
            Now.AddDays(-1), null, "family access", actor.AccountId));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RevokeAsync(
            actor.Principal, new RevokeApartmentAccessRequest(Guid.NewGuid(), actor.AccountId, "reason")));

        await _service.RevokeAsync(actor.Principal, new RevokeApartmentAccessRequest(grantId, actor.AccountId, "reason"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RevokeAsync(
            actor.Principal, new RevokeApartmentAccessRequest(grantId, actor.AccountId, "reason")));
    }

    [Fact]
    public async Task RevokeAsync_RequiresTheCurrentPermissionGrant()
    {
        var actor = await SeedActorAsync();
        var resident = await SeedResidentAsync();
        var grantId = await _service.GrantAsync(actor.Principal, new GrantApartmentAccessRequest(
            BuildingId, ApartmentId, resident, ApartmentAccessGrantType.Family,
            Now.AddDays(-1), null, "family access", actor.AccountId));

        await using (var db = new AppDbContext(_options))
        {
            db.RolePermissions.RemoveRange(db.RolePermissions);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _service.RevokeAsync(
            actor.Principal, new RevokeApartmentAccessRequest(grantId, actor.AccountId, "reason")));
    }

    // ----------------------------------------------------------------
    // Helpers
    // ----------------------------------------------------------------

    private async Task<(Guid AccountId, ClaimsPrincipal Principal)> SeedActorAsync(bool grantPermission = true)
    {
        var accountId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var stamp = "actor-stamp";
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Actor", CreatedAtUtc = Now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = stamp, CreatedAtUtc = Now
        });
        db.UserTwoFactorSettings.Add(new UserTwoFactorSettingEntity
        {
            AccountId = accountId, IsEnabled = true,
            SecretCiphertext = new byte[] { 1 }, KeyVersion = "test", EnrolledAtUtc = Now.AddDays(-1)
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "access-manager", DisplayName = "Access manager", IsActive = true
        });
        if (grantPermission)
        {
            db.RolePermissions.Add(new RolePermissionEntity
            {
                RoleKey = "access-manager", PermissionKey = "apartment.access.grant.manage",
                Effect = (byte)AuthorizationEffect.Allow
            });
        }
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "access-manager",
            ScopeType = (byte)AuthorizationScopeType.Building,
            ScopeBuildingId = BuildingId,
            ValidFromUtc = Now.AddDays(-1), GrantedAtUtc = Now.AddDays(-1)
        });
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = ApartmentId, Number = 1 });
        await db.SaveChangesAsync();
        return (accountId, Principal(accountId, stamp, Now.AddMinutes(-1)));
    }

    private async Task<Guid> SeedResidentAsync(bool archived = false)
    {
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Resident", IsArchived = archived, CreatedAtUtc = Now
        });
        await db.SaveChangesAsync();
        return personId;
    }

    private static ClaimsPrincipal Principal(Guid accountId, string stamp, DateTime? mfaVerifiedAtUtc = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, accountId.ToString("D")),
            new("securityStamp", stamp)
        };
        if (mfaVerifiedAtUtc.HasValue)
            claims.Add(new Claim("mfaVerifiedAtUtc", mfaVerifiedAtUtc.Value.ToString("O",
                System.Globalization.CultureInfo.InvariantCulture)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "test"));
    }

    private sealed class FixedTimeProvider(DateTime now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(now, TimeSpan.Zero);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
