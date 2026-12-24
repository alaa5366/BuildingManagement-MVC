using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the tenant-oriented purposes of <see cref="IdentityLookupService.SearchAsync"/>: the
/// tenant-owner eligibility filter (active password credential and phone) and the tenant-member
/// context requirement plus exclusion of existing active memberships.
/// </summary>
public sealed class IdentityLookupTenantCoverageS25
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("identity-lookup-tenant-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static IdentityLookupService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options));

    private static IdentityLookupQuery Query(
        string term, string? purpose, Guid? contextId = null) =>
        new(term, "account", null, purpose, contextId, 1, 20, true, null);

    private static PersonEntity Person(string name, string? phone = null, bool archived = false) => new()
    {
        PersonId = Guid.NewGuid(), DisplayName = name, PrimaryPhone = phone,
        IsArchived = archived, CreatedAtUtc = DateTime.UtcNow
    };

    private static UserCredentialEntity Credential(
        Guid accountId, string algorithm = "BCrypt.Net-Next", byte type = 0,
        DateTime? expiresAtUtc = null, DateTime? revokedAtUtc = null) => new()
        {
            CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = type,
            CredentialHash = "synthetic-hash", HashAlgorithm = algorithm,
            CreatedAtUtc = DateTime.UtcNow.AddDays(-1),
            ExpiresAtUtc = expiresAtUtc, RevokedAtUtc = revokedAtUtc
        };

    private static void AddAccount(
        AppDbContext db, string name, string? phone, byte status, UserCredentialEntity? credential,
        bool archived = false)
    {
        var person = Person(name, phone, archived);
        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(), PersonId = person.PersonId, AccountStatus = status,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Persons.Add(person);
        db.UserAccounts.Add(account);
        if (credential != null)
        {
            credential.AccountId = account.AccountId;
            db.UserCredentials.Add(credential);
        }
    }

    [Fact]
    public async Task AccountSearch_TenantOwnerPurposeRequiresPhoneAndActiveBcryptPassword()
    {
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        await using (var db = new AppDbContext(options))
        {
            AddAccount(db, "Owner Valid", "0100", 1, Credential(Guid.Empty));
            AddAccount(db, "Owner BcryptV1", "0101", 1, Credential(Guid.Empty, "bcrypt-v1"));
            AddAccount(db, "Owner Revoked", "0102", 1, Credential(Guid.Empty, revokedAtUtc: now));
            AddAccount(db, "Owner Expired", "0103", 1, Credential(Guid.Empty, expiresAtUtc: now.AddMinutes(-1)));
            AddAccount(db, "Owner WrongType", "0104", 1, Credential(Guid.Empty, type: 1));
            AddAccount(db, "Owner WrongAlgorithm", "0105", 1, Credential(Guid.Empty, "plain-text"));
            AddAccount(db, "Owner NoCredential", "0106", 1, null);
            AddAccount(db, "Owner NoPhone", null, 1, Credential(Guid.Empty));
            AddAccount(db, "Owner Inactive", "0107", 0, Credential(Guid.Empty));
            AddAccount(db, "Owner Archived", "0108", 1, Credential(Guid.Empty), archived: true);
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Owner", "tenant-owner"));

        Assert.Equal(IdentityLookupOutcome.Ok, result.Outcome);
        Assert.Equal(new[] { "Owner BcryptV1", "Owner Valid" }, result.Items.Select(item => item.Label));
    }

    [Fact]
    public async Task AccountSearch_TenantMemberPurposeRequiresContextAndExcludesActiveMemberships()
    {
        var options = CreateOptions();
        var tenantId = Guid.NewGuid();
        var otherTenantId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        await using (var db = new AppDbContext(options))
        {
            var memberships = new[]
            {
                ("Member Active", tenantId, TenantMembershipStatus.Active),
                ("Member OtherTenant", otherTenantId, TenantMembershipStatus.Active),
                ("Member Revoked", tenantId, TenantMembershipStatus.Revoked),
                ("Member Suspended", tenantId, TenantMembershipStatus.Suspended),
                ("Member None", Guid.Empty, (TenantMembershipStatus?)null)
            };
            foreach (var (name, tenant, status) in memberships)
            {
                AddAccount(db, name, "0100", 1, Credential(Guid.Empty));
                var accountId = db.UserAccounts.Local.Single(account =>
                    account.PersonId == db.Persons.Local.Single(person => person.DisplayName == name).PersonId).AccountId;
                if (status != null)
                {
                    db.TenantMemberships.Add(new TenantMembershipEntity
                    {
                        MembershipId = Guid.NewGuid(), TenantId = tenant, AccountId = accountId,
                        Role = TenantMembershipRole.Owner, Status = status.Value,
                        CreatedAtUtc = now, JoinedAtUtc = now
                    });
                }
            }
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var withoutContext = await service.SearchAsync(Query("Member", "tenant-member"));
        var withContext = await service.SearchAsync(Query("Member", "tenant-member", tenantId));

        Assert.Equal(IdentityLookupOutcome.TenantContextRequired, withoutContext.Outcome);
        Assert.Equal(
            new[] { "Member None", "Member OtherTenant", "Member Revoked", "Member Suspended" },
            withContext.Items.Select(item => item.Label));
    }
}
