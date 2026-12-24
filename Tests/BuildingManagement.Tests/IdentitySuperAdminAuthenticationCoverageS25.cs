using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="IdentityAccountAuthenticationService.AuthenticateSuperAdminAsync"/>:
/// allow-list gating, account/person state, the global active SuperAdmin assignment conditions,
/// credential eligibility, and the successful principal payload.
/// </summary>
[Collection("SuperAdmin configuration")]
public sealed class IdentitySuperAdminAuthenticationCoverageS25
{
    private const string AllowedEmail = "superadmin@example.invalid";
    private const string Password = "SuperAdmin-Password-42!";
    private static readonly BcryptPasswordHasher Hasher = new();

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("superadmin-auth-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static IdentityAccountAuthenticationService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options), Hasher);

    private static UserCredentialEntity Credential(
        Guid accountId, string password, string algorithm = "BCrypt.Net-Next", byte type = 0,
        DateTime? expiresAtUtc = null, DateTime? revokedAtUtc = null, DateTime? createdAtUtc = null) => new()
        {
            CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = type,
            CredentialHash = Hasher.Hash(password), HashAlgorithm = algorithm,
            CreatedAtUtc = createdAtUtc ?? DateTime.UtcNow.AddMinutes(-1),
            ExpiresAtUtc = expiresAtUtc, RevokedAtUtc = revokedAtUtc
        };

    private static async Task<Guid> SeedSuperAdminAsync(
        DbContextOptions<AppDbContext> options,
        Action<UserAccountEntity>? configureAccount = null,
        Action<RoleDefinitionEntity>? configureRole = null,
        Action<UserRoleAssignmentEntity>? configureAssignment = null,
        Action<AppDbContext, Guid>? addExtras = null,
        bool archived = false)
    {
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Super Admin", IsArchived = archived, CreatedAtUtc = now
        });
        var account = new UserAccountEntity
        {
            AccountId = accountId, PersonId = personId, AccountStatus = 1,
            NormalizedEmail = AllowedEmail.ToUpperInvariant(), SecurityStamp = "stamp", CreatedAtUtc = now
        };
        configureAccount?.Invoke(account);
        db.UserAccounts.Add(account);
        var role = new RoleDefinitionEntity
        {
            RoleKey = "superadmin", DisplayName = "Super Administrator", IsSystemRole = true, IsActive = true
        };
        configureRole?.Invoke(role);
        db.RoleDefinitions.Add(role);
        var assignment = new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "superadmin",
            ScopeType = 0, ValidFromUtc = now.AddMinutes(-1), GrantedAtUtc = now.AddMinutes(-1)
        };
        configureAssignment?.Invoke(assignment);
        db.UserRoleAssignments.Add(assignment);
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
    public async Task AuthenticateSuperAdminAsync_RejectsMissingOrDisallowedIdentifiers(
        string? email, string? password)
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);

        var result = await CreateService(CreateOptions()).AuthenticateSuperAdminAsync(email!, password!);

        Assert.False(result.Success);
        Assert.Equal("wrong-credentials", result.Error);
    }

    [Fact]
    public async Task AuthenticateSuperAdminAsync_RejectsUnknownAccount()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);

        var result = await CreateService(CreateOptions()).AuthenticateSuperAdminAsync(AllowedEmail, Password);

        Assert.False(result.Success);
        Assert.Equal("wrong-credentials", result.Error);
    }

    [Theory]
    [InlineData((byte)0, false)]
    [InlineData((byte)2, false)]
    [InlineData((byte)1, true)]
    public async Task AuthenticateSuperAdminAsync_RejectsInactiveOrArchivedAccount(byte status, bool archived)
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        await SeedSuperAdminAsync(options,
            configureAccount: account => account.AccountStatus = status,
            archived: archived,
            addExtras: (db, accountId) => db.UserCredentials.Add(Credential(accountId, Password)));

        var result = await CreateService(options).AuthenticateSuperAdminAsync(AllowedEmail, Password);

        Assert.False(result.Success);
        Assert.Equal("wrong-credentials", result.Error);
    }

    [Theory]
    [InlineData("inactive-role")]
    [InlineData("revoked")]
    [InlineData("expired")]
    [InlineData("future")]
    [InlineData("building-scope")]
    [InlineData("apartment-scope")]
    [InlineData("wrong-role")]
    public async Task AuthenticateSuperAdminAsync_RequiresActiveGlobalSuperAdminAssignment(string variant)
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        Action<RoleDefinitionEntity>? role = null;
        Action<UserRoleAssignmentEntity>? assignment;
        switch (variant)
        {
            case "inactive-role":
                role = item => item.IsActive = false;
                assignment = null;
                break;
            case "revoked":
                assignment = item => item.RevokedAtUtc = now;
                break;
            case "expired":
                assignment = item => item.ValidToUtc = now.AddMinutes(-1);
                break;
            case "future":
                assignment = item => item.ValidFromUtc = now.AddDays(1);
                break;
            case "building-scope":
                assignment = item => { item.ScopeType = 1; item.ScopeBuildingId = "b1"; };
                break;
            case "apartment-scope":
                assignment = item => { item.ScopeType = 2; item.ScopeApartmentId = "a1"; };
                break;
            default:
                assignment = item => item.RoleKey = "admin";
                break;
        }
        await SeedSuperAdminAsync(options,
            configureRole: role,
            configureAssignment: assignment,
            addExtras: (db, accountId) => db.UserCredentials.Add(Credential(accountId, Password)));

        var result = await CreateService(options).AuthenticateSuperAdminAsync(AllowedEmail, Password);

        Assert.False(result.Success);
        Assert.Equal("wrong-credentials", result.Error);
    }

    [Fact]
    public async Task AuthenticateSuperAdminAsync_RejectsExpiredRevokedWrongTypeOrWrongAlgorithmCredentials()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        await SeedSuperAdminAsync(options, addExtras: (db, accountId) =>
        {
            db.UserCredentials.AddRange(
                Credential(accountId, Password, expiresAtUtc: now.AddMinutes(-1)),
                Credential(accountId, Password, revokedAtUtc: now.AddMinutes(-1)),
                Credential(accountId, Password, type: 1),
                Credential(accountId, Password, algorithm: "plain-text"),
                Credential(accountId, "Different-Password-42!"));
        });

        var result = await CreateService(options).AuthenticateSuperAdminAsync(AllowedEmail, Password);

        Assert.False(result.Success);
        Assert.Equal("wrong-credentials", result.Error);
    }

    [Fact]
    public async Task AuthenticateSuperAdminAsync_AcceptsBcryptV1Credential_AndReturnsPrincipalPayload()
    {
        SuperAdminIdentityPolicy.Configure(AllowedEmail);
        var options = CreateOptions();
        var accountId = await SeedSuperAdminAsync(options, addExtras: (db, id) =>
        {
            db.UserCredentials.Add(Credential(id, Password, algorithm: "bcrypt-v1"));
            db.RolePermissions.AddRange(
                new RolePermissionEntity { RoleKey = "superadmin", PermissionKey = "buildings.manage", Effect = 1 },
                new RolePermissionEntity { RoleKey = "superadmin", PermissionKey = "audit.view.all", Effect = 1 },
                new RolePermissionEntity { RoleKey = "superadmin", PermissionKey = "denied.permission", Effect = 0 },
                new RolePermissionEntity { RoleKey = "admin", PermissionKey = "admin.permission", Effect = 1 });
        });

        var result = await CreateService(options).AuthenticateSuperAdminAsync(
            "  SuperAdmin@Example.Invalid  ", Password);

        Assert.True(result.Success);
        Assert.True(result.UsesTargetIdentity);
        Assert.Equal("superadmin", result.Role);
        Assert.Equal(accountId.ToString("D"), result.Uid);
        Assert.Equal(AllowedEmail.ToUpperInvariant(), result.Email);
        Assert.Equal("Super Admin", result.Name);
        Assert.Equal("stamp", result.SecurityStamp);
        Assert.Equal(
            new[] { "audit.view.all", "buildings.manage" },
            result.Permissions.OrderBy(value => value, StringComparer.Ordinal));
    }
}
