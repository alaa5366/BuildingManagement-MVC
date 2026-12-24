using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the account-handling branches of the legacy apartment migration in
/// <see cref="ResidentsService"/>: closed-account reactivation, credential preservation,
/// legacy PIN import, profile enrichment and the resulting audit entry.
/// </summary>
public sealed class ResidentsServiceMigrationAccountsCoverageS10Tests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    private static async Task<(Guid PersonId, Guid AccountId)> SeedPersonWithAccountAsync(
        ResidentsServiceTestContext context, string name, string? phone, byte accountStatus = 0)
    {
        await using var db = context.CreateDb();
        var person = new PersonEntity
        {
            PersonId = Guid.NewGuid(), DisplayName = name, PrimaryPhone = phone, CreatedAtUtc = Now
        };
        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(), PersonId = person.PersonId, AccountStatus = accountStatus,
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = Now
        };
        db.Persons.Add(person);
        db.UserAccounts.Add(account);
        await db.SaveChangesAsync();
        return (person.PersonId, account.AccountId);
    }

    private static ApartmentOccupancyEntity Occupancy(string apartmentId, Guid personId) => new()
    {
        OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = apartmentId,
        PersonId = personId, ValidFromUtc = Now.AddDays(-2), RecordedAtUtc = Now.AddDays(-2)
    };

    private static ResidentsService ServiceWith(ResidentsServiceTestContext context, IAuditLogger audit,
        IPasswordHasher? hasher = null) =>
        new(context.Factory, audit, hasher ?? new BcryptPasswordHasher(),
            new TenantMembershipProvisioner(), NullLogger<ResidentsService>.Instance);

    [Fact]
    public async Task Migrate_ReactivatesClosedAccountAndRevokesItsCredentials()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(phone: "01000000005");
        var (_, accountId) = await SeedPersonWithAccountAsync(context, "Returning", "+201000000005", accountStatus: 3);
        await using (var seed = context.CreateDb())
        {
            seed.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = 0,
                CredentialHash = "hash", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = Now
            });
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(1, result.EntriesMigrated);
        await using var db = context.CreateDb();
        var account = await db.UserAccounts.SingleAsync();
        Assert.Equal((byte)0, account.AccountStatus);
        Assert.True(account.MustChangePin);
        Assert.NotNull((await db.UserCredentials.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task Migrate_KeepsClosedAccount_WhenAnotherActiveRoleExists()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(phone: "01000000006");
        var (_, accountId) = await SeedPersonWithAccountAsync(context, "Admin", "+201000000006", accountStatus: 3);
        await using (var seed = context.CreateDb())
        {
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "building-admin",
                ScopeType = 1, ScopeBuildingId = "b1", ValidFromUtc = Now.AddDays(-1),
                GrantedAtUtc = Now.AddDays(-1)
            });
            await seed.SaveChangesAsync();
        }

        await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        await using var db = context.CreateDb();
        Assert.Equal((byte)3, (await db.UserAccounts.SingleAsync()).AccountStatus);
    }

    [Fact]
    public async Task Migrate_SameLegacyPinForSharedIdentity_IsImportedOnce()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Shared", phone: "01000000007");
        await context.SeedApartmentAsync("b1", "a2", owner: "Shared", phone: "01000000007");
        await using (var seed = context.CreateDb())
        {
            (await seed.Apartments.SingleAsync(item => item.Id == "a1")).Pin = "246810";
            (await seed.Apartments.SingleAsync(item => item.Id == "a2")).Pin = "246810";
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(2, result.EntriesMigrated);
        await using var db = context.CreateDb();
        Assert.Single(await db.UserCredentials.ToListAsync());
    }

    [Fact]
    public async Task Migrate_DoesNotReplaceAnActiveCredential()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(phone: "01000000008");
        var (_, accountId) = await SeedPersonWithAccountAsync(context, "Credential Owner", "+201000000008");
        await using (var seed = context.CreateDb())
        {
            seed.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = 0,
                CredentialHash = "hash", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = Now
            });
            (await seed.Apartments.SingleAsync()).Pin = "135790";
            await seed.SaveChangesAsync();
        }

        await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        await using var db = context.CreateDb();
        Assert.Single(await db.UserCredentials.ToListAsync());
    }

    [Fact]
    public async Task Migrate_WhenPinHashingThrows_RecordsFailure()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            (await seed.Apartments.SingleAsync()).Pin = "123456";
            await seed.SaveChangesAsync();
        }
        var service = ServiceWith(context, new Mock<IAuditLogger>().Object, new ThrowingPasswordHasher());

        var result = await service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(1, result.EntriesFailed);
        Assert.Contains(result.Errors, item => item.Contains("migration failed (InvalidOperationException)"));
    }

    [Fact]
    public async Task Migrate_RealRunWithFailures_AuditsWarningSeverity()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Good", phone: "01000000011");
        await context.SeedApartmentAsync("b1", "a2", owner: "Bad", phone: "01000000012");
        await using (var seed = context.CreateDb())
        {
            var first = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "First" };
            var second = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Second" };
            seed.Persons.AddRange(first, second);
            seed.ApartmentOccupancies.AddRange(
                Occupancy("a2", first.PersonId), Occupancy("a2", second.PersonId));
            await seed.SaveChangesAsync();
        }
        var audit = new Mock<IAuditLogger>();
        string? severity = null;
        object? metadata = null;
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Callback<string, string?, string?, string?, string?, object?, string>((_, _, _, _, _, captured, capturedSeverity) =>
            {
                metadata = captured;
                severity = capturedSeverity;
            })
            .Returns(Task.CompletedTask);
        var service = ServiceWith(context, audit.Object);

        var result = await service.MigrateFromApartmentsAsync("b1", dryRun: false, actorId: Guid.NewGuid().ToString("D"));

        Assert.Equal(1, result.EntriesMigrated);
        Assert.Equal(1, result.EntriesFailed);
        Assert.Equal("warning", severity);
        Assert.NotNull(metadata);
    }

    [Fact]
    public async Task Migrate_RecordsActorOnCreatedOccupancyAndAssignment()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var actor = Guid.NewGuid();

        await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false, actorId: actor.ToString("D"));

        await using var db = context.CreateDb();
        Assert.Equal<Guid?>(actor, (await db.ApartmentOccupancies.SingleAsync()).RecordedByAccountId);
        Assert.Equal<Guid?>(actor, (await db.UserRoleAssignments.SingleAsync()).GrantedByAccountId);
    }

    [Fact]
    public async Task Migrate_EnrichesLinkedPersonFromApartmentData()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync(phone: "01000000031");
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity
            {
                PersonId = personId, DisplayName = "", PrimaryPhone = null, Whatsapp = null,
                PrimaryEmail = "existing@example.test", CreatedAtUtc = Now
            });
            seed.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = 0,
                SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = Now
            });
            seed.ApartmentOccupancies.Add(Occupancy("a1", personId));
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: false);

        Assert.Equal(1, result.EntriesMigrated);
        await using var db = context.CreateDb();
        var person = await db.Persons.SingleAsync();
        Assert.Equal("Owner", person.DisplayName);
        Assert.Equal("+201000000031", person.PrimaryPhone);
        Assert.Equal("+201000000031", person.Whatsapp);
        Assert.Equal("EXISTING@EXAMPLE.TEST", (await db.UserAccounts.SingleAsync()).NormalizedEmail);
    }

    private sealed class ThrowingPasswordHasher : IPasswordHasher
    {
        public string Hash(string password) => password;
        public bool Verify(string password, string hash) => false;
        public string HashPin(string pin) => throw new InvalidOperationException("hash failure");
        public bool VerifyPin(string pin, string hash) => false;
    }
}
