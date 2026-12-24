using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="IdentityAccountAuthenticationService.BootstrapSuperAdminAsync"/>: input
/// gating without database access, account-state rollbacks, credential short-circuits, role
/// creation/activation, catalog permission seeding, assignment reuse, and stamp rotation.
/// </summary>
[Collection("SuperAdmin configuration")]
public sealed class IdentitySuperAdminBootstrapCoverageS25
{
    private const string AllowedEmail = "superadmin@example.invalid";
    private const string Password = "Bootstrap-Password-42!";
    private static readonly BcryptPasswordHasher Hasher = new();

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private sealed class ThrowingContextFactory : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() =>
            throw new InvalidOperationException("The database must not be touched for invalid input.");
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The database must not be touched for invalid input.");
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("superadmin-bootstrap-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static IdentityAccountAuthenticationService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options), Hasher);

    private static UserCredentialEntity Credential(
        Guid accountId, string password, string algorithm = "BCrypt.Net-Next", byte type = 0,
        DateTime? expiresAtUtc = null, DateTime? revokedAtUtc = null) => new()
        {
            CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = type,
            CredentialHash = Hasher.Hash(password), HashAlgorithm = algorithm,
            CreatedAtUtc = DateTime.UtcNow.AddMinutes(-1),
            ExpiresAtUtc = expiresAtUtc, RevokedAtUtc = revokedAtUtc
        };

    private static async Task<Guid> SeedAccountAsync(
        DbContextOptions<AppDbContext> options, byte status = 1, bool archived = false,
        Action<AppDbContext, Guid>? addExtras = null)
    {
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Super Admin", IsArchived = archived, CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = status,
            NormalizedEmail = AllowedEmail.ToUpperInvariant(), SecurityStamp = "before", CreatedAtUtc = now
        });
        addExtras?.Invoke(db, accountId);
        await db.SaveChangesAsync();
        return accountId;
    }

    [Theory]
    [InlineData(null, Password)]
    [InlineData("", Password)]
    [InlineData("   ", Password)]
    [InlineData("stranger@example.invalid", Password)]
    [InlineData(AllowedEmail, null)]
    [InlineData(AllowedEmail, "")]
    [InlineData(AllowedEmail, "too-short-13c")]
    [InlineData(AllowedEmail, "              ")]
    public async Task BootstrapSuperAdminAsync_RejectsInvalidInputWithoutTouchingTheDatabase(
        string? email, string? password)
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var service = new IdentityAccountAuthenticationService(new ThrowingContextFactory(), Hasher);

        var created = await service.BootstrapSuperAdminAsync(email!, password!);

        Assert.False(created);
    }

    [Theory]
    [InlineData(false, (byte)1, false)]
    [InlineData(true, (byte)0, false)]
    [InlineData(true, (byte)2, false)]
    [InlineData(true, (byte)1, true)]
    public async Task BootstrapSuperAdminAsync_ReturnsFalse_WhenAccountIsMissingInactiveOrArchived(
        bool seed, byte status, bool archived)
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        if (seed) await SeedAccountAsync(options, status, archived);

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.False(created);
        await using var db = new AppDbContext(options);
        Assert.Empty(await db.UserCredentials.ToListAsync());
        Assert.Empty(await db.UserRoleAssignments.ToListAsync());
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_ReturnsTrue_WhenActiveCredentialAlreadyMatches()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var accountId = await SeedAccountAsync(options,
            addExtras: (db, id) => db.UserCredentials.Add(Credential(id, Password)));

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.True(created);
        await using var db = new AppDbContext(options);
        Assert.Equal(1, await db.UserCredentials.CountAsync());
        Assert.Empty(await db.UserRoleAssignments.ToListAsync());
        Assert.Empty(await db.RoleDefinitions.ToListAsync());
        Assert.Equal("before", (await db.UserAccounts.SingleAsync(item => item.AccountId == accountId)).SecurityStamp);
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_ReturnsFalse_WhenActiveCredentialDoesNotMatch()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        await SeedAccountAsync(options,
            addExtras: (db, id) => db.UserCredentials.Add(Credential(id, "Other-Password-42!")));

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.False(created);
        await using var db = new AppDbContext(options);
        Assert.Equal(1, await db.UserCredentials.CountAsync());
        Assert.Equal("before", (await db.UserAccounts.SingleAsync()).SecurityStamp);
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_IgnoresInactiveCredentialKindsAndAddsAPassword()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        var accountId = await SeedAccountAsync(options, addExtras: (db, id) => db.UserCredentials.AddRange(
            Credential(id, Password, expiresAtUtc: now.AddMinutes(-1)),
            Credential(id, Password, revokedAtUtc: now.AddMinutes(-1)),
            Credential(id, Password, type: 1)));

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.True(created);
        await using var db = new AppDbContext(options);
        Assert.Equal(4, await db.UserCredentials.CountAsync());
        var active = await db.UserCredentials.SingleAsync(item =>
            item.AccountId == accountId && item.RevokedAtUtc == null && item.ExpiresAtUtc == null && item.CredentialType == 0);
        Assert.True(Hasher.Verify(Password, active.CredentialHash));
        Assert.NotEqual("before", (await db.UserAccounts.SingleAsync()).SecurityStamp);
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_ReturnsFalse_WhenSuperAdminRoleIsInactive()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var accountId = await SeedAccountAsync(options, addExtras: (db, _) =>
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "superadmin", DisplayName = "Super Administrator", IsActive = false
            }));

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.False(created);
        await using var db = new AppDbContext(options);
        Assert.Empty(await db.UserCredentials.ToListAsync());
        Assert.Empty(await db.UserRoleAssignments.ToListAsync());
        Assert.Equal("before", (await db.UserAccounts.SingleAsync(item => item.AccountId == accountId)).SecurityStamp);
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_CreatesRoleCatalogPermissionsAssignmentAndCredential()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var accountId = await SeedAccountAsync(options);

        var created = await CreateService(options).BootstrapSuperAdminAsync(AllowedEmail, Password);

        Assert.True(created);
        await using var db = new AppDbContext(options);
        var role = await db.RoleDefinitions.SingleAsync();
        Assert.Equal("superadmin", role.RoleKey);
        Assert.Equal("Super Administrator", role.DisplayName);
        Assert.True(role.IsSystemRole);
        Assert.True(role.IsActive);

        var expectedPermissions = DefaultAuthorizationPermissionCatalog.SystemGrantablePermissions
            .Select(item => item.Key).OrderBy(value => value, StringComparer.Ordinal);
        Assert.Equal(expectedPermissions, (await db.RolePermissions.ToListAsync())
            .Select(item => item.PermissionKey).OrderBy(value => value, StringComparer.Ordinal));
        Assert.All(await db.RolePermissions.ToListAsync(), item => Assert.Equal(1, (int)item.Effect));

        var assignment = await db.UserRoleAssignments.SingleAsync();
        Assert.Equal(accountId, assignment.AccountId);
        Assert.Equal("superadmin", assignment.RoleKey);
        Assert.Equal(0, assignment.ScopeType);
        Assert.Null(assignment.ScopeBuildingId);
        Assert.Null(assignment.ScopeApartmentId);
        Assert.Contains("bootstrap", assignment.GrantReason, StringComparison.OrdinalIgnoreCase);

        var credential = await db.UserCredentials.SingleAsync();
        Assert.Equal("BCrypt.Net-Next", credential.HashAlgorithm);
        Assert.True(Hasher.Verify(Password, credential.CredentialHash));
        Assert.NotEqual("before", (await db.UserAccounts.SingleAsync()).SecurityStamp);
    }

    [Fact]
    public async Task BootstrapSuperAdminAsync_AddsOnlyMissingPermissions_AndReusesAssignment()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var catalogKey = DefaultAuthorizationPermissionCatalog.SystemGrantablePermissions.First().Key;
        var expectedPermissionCount = DefaultAuthorizationPermissionCatalog.SystemGrantablePermissions.Count;
        var now = DateTime.UtcNow;
        var accountId = await SeedAccountAsync(options, addExtras: (db, id) =>
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "superadmin", DisplayName = "Super Administrator", IsActive = true
            });
            db.RolePermissions.AddRange(
                new RolePermissionEntity { RoleKey = "superadmin", PermissionKey = catalogKey, Effect = 1 },
                new RolePermissionEntity { RoleKey = "superadmin", PermissionKey = "custom.permission", Effect = 1 });
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = id, RoleKey = "superadmin",
                ScopeType = 0, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now.AddDays(-1)
            });
        });

        var service = CreateService(options);
        Assert.True(await service.BootstrapSuperAdminAsync(AllowedEmail, Password));
        Assert.True(await service.BootstrapSuperAdminAsync(AllowedEmail, Password));

        await using var db = new AppDbContext(options);
        Assert.Equal(1, await db.RolePermissions.CountAsync(item => item.PermissionKey == catalogKey));
        Assert.Equal(1, await db.RolePermissions.CountAsync(item => item.PermissionKey == "custom.permission"));
        Assert.Equal(expectedPermissionCount + 1, await db.RolePermissions.CountAsync());
        Assert.Equal(1, await db.UserRoleAssignments.CountAsync(item => item.AccountId == accountId));
        Assert.Single(await db.UserCredentials.ToListAsync());
    }
}
