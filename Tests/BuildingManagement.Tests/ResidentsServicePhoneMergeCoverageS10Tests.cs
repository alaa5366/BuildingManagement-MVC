using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the duplicate-phone identity consolidation preview used by the legacy migration,
/// including the canonical-person simulation, account status previews and the safeguards that
/// reject ambiguous external logins or two-factor state.
/// </summary>
public sealed class ResidentsServicePhoneMergeCoverageS10Tests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public async Task DryRun_DuplicatePhoneWithoutAccounts_PreviewsPersonConsolidation()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000010");
        await context.SeedApartmentAsync("b1", "a2", owner: "", phone: "");
        await SeedPersonAsync(context, "Canonical", "01000000010", Now.AddDays(-2));
        var duplicateId = await SeedPersonAsync(context, "Duplicate", "+201000000010", Now.AddDays(-1),
            email: "duplicate@example.test", whatsapp: "wa", photo: "photo");
        await using (var seed = context.CreateDb())
        {
            seed.ApartmentOccupancies.Add(Occupancy("a2", duplicateId));
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Contains("Duplicate phone identity rows consolidated: 1", result.Details);
        await using var verify = context.CreateDb();
        Assert.Equal(2, await verify.Persons.CountAsync());
        Assert.Equal(duplicateId, (await verify.ApartmentOccupancies.SingleAsync()).PersonId);
    }

    [Fact]
    public async Task DryRun_DuplicatePhoneWithSingleAccount_KeepsTheAccountAndPreviewsPersonMerge()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000011");
        var canonicalId = await SeedPersonAsync(context, "Canonical", "01000000011", Now.AddDays(-2));
        await SeedPersonAsync(context, "Duplicate", "01000000011", Now.AddDays(-1));
        await SeedAccountAsync(context, canonicalId, status: 1, mustChangePin: true);

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Contains("Duplicate phone identity rows consolidated: 1", result.Details);
        await using var verify = context.CreateDb();
        Assert.Single(await verify.UserAccounts.ToListAsync());
        Assert.Equal(2, await verify.Persons.CountAsync());
    }

    [Fact]
    public async Task DryRun_DuplicatePhoneAccounts_SimulatesCredentialAssignmentAndOccupancyRepoint()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000012");
        await context.SeedApartmentAsync("b1", "a2", owner: "", phone: "");
        var firstPerson = await SeedPersonAsync(context, "First", "01000000012", Now.AddDays(-3));
        var secondPerson = await SeedPersonAsync(context, "Second", "01000000012", Now.AddDays(-2));
        var firstAccount = await SeedAccountAsync(context, firstPerson, status: 2, mustChangePin: true);
        var secondAccount = await SeedAccountAsync(context, secondPerson, status: 1,
            lastLogin: Now.AddHours(-1));
        await using (var seed = context.CreateDb())
        {
            seed.UserCredentials.AddRange(
                new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(), AccountId = firstAccount, CredentialType = 0,
                    CredentialHash = "h1", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = Now
                },
                new UserCredentialEntity
                {
                    CredentialId = Guid.NewGuid(), AccountId = secondAccount, CredentialType = 0,
                    CredentialHash = "h2", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = Now
                });
            seed.UserRoleAssignments.AddRange(
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = firstAccount, RoleKey = "resident",
                    ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "a1",
                    ValidFromUtc = Now.AddDays(-2), GrantedAtUtc = Now.AddDays(-2),
                    GrantedByAccountId = secondAccount, RevokedByAccountId = secondAccount
                },
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = secondAccount, RoleKey = "resident",
                    ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "a1",
                    ValidFromUtc = Now.AddDays(-2), GrantedAtUtc = Now.AddDays(-2)
                });
            seed.ApartmentOccupancies.Add(Occupancy("a2", secondPerson));
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Contains("Duplicate phone identity rows consolidated: 1", result.Details);
        await using var verify = context.CreateDb();
        Assert.Equal(2, await verify.UserAccounts.CountAsync());
        Assert.Equal(2, await verify.Persons.CountAsync());
        Assert.Equal(secondPerson, (await verify.ApartmentOccupancies.SingleAsync()).PersonId);
    }

    [Theory]
    [InlineData(1, 3)]
    [InlineData(0, 2)]
    [InlineData(2, 3)]
    [InlineData(3, 3)]
    public async Task DryRun_DuplicatePhoneAccounts_PreviewsCanonicalAccountStatus(int firstStatus, int secondStatus)
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000013");
        var firstPerson = await SeedPersonAsync(context, "First", "01000000013", Now.AddDays(-2));
        var secondPerson = await SeedPersonAsync(context, "Second", "01000000013", Now.AddDays(-1));
        await SeedAccountAsync(context, firstPerson, status: (byte)firstStatus);
        await SeedAccountAsync(context, secondPerson, status: (byte)secondStatus);

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Contains("Duplicate phone identity rows consolidated: 1", result.Details);
    }

    [Fact]
    public async Task DryRun_MultipleExternalLoginsForSharedPhone_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000014");
        var firstPerson = await SeedPersonAsync(context, "First", "01000000014");
        var secondPerson = await SeedPersonAsync(context, "Second", "01000000014");
        await SeedAccountAsync(context, firstPerson, status: 1,
            externalProvider: "provider-a", externalSubject: "subject-a");
        await SeedAccountAsync(context, secondPerson, status: 1,
            externalProvider: "provider-b", externalSubject: "subject-b");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MigrateFromApartmentsAsync("b1", dryRun: true));

        Assert.Equal("phone-identity-merge-has-multiple-external-logins", error.Message);
    }

    [Fact]
    public async Task DryRun_MultipleEnabledTwoFactorSettingsForSharedPhone_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000015");
        var firstPerson = await SeedPersonAsync(context, "First", "01000000015");
        var secondPerson = await SeedPersonAsync(context, "Second", "01000000015");
        var firstAccount = await SeedAccountAsync(context, firstPerson, status: 1);
        var secondAccount = await SeedAccountAsync(context, secondPerson, status: 1);
        await using (var seed = context.CreateDb())
        {
            seed.UserTwoFactorSettings.AddRange(
                new UserTwoFactorSettingEntity { AccountId = firstAccount, IsEnabled = true },
                new UserTwoFactorSettingEntity { AccountId = secondAccount, IsEnabled = true });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.MigrateFromApartmentsAsync("b1", dryRun: true));

        Assert.Equal("phone-identity-merge-has-multiple-enabled-two-factor-settings", error.Message);
    }

    [Fact]
    public async Task DryRun_SuperAdminPersonIsExcludedFromSharedPhoneMerge()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1", owner: "Owner", phone: "01000000016");
        var superAdminPerson = await SeedPersonAsync(context, "Super Admin", "01000000016");
        await SeedPersonAsync(context, "Resident", "01000000016");
        var superAdminAccount = await SeedAccountAsync(context, superAdminPerson, status: 1);
        await using (var seed = context.CreateDb())
        {
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = superAdminAccount, RoleKey = "superadmin",
                ScopeType = 1, ValidFromUtc = Now.AddDays(-1), GrantedAtUtc = Now.AddDays(-1)
            });
            await seed.SaveChangesAsync();
        }

        var result = await context.Service.MigrateFromApartmentsAsync("b1", dryRun: true);

        Assert.Contains("Duplicate phone identity rows consolidated: 0", result.Details);
        await using var verify = context.CreateDb();
        Assert.Equal(2, await verify.Persons.CountAsync());
    }

    private static async Task<Guid> SeedPersonAsync(ResidentsServiceTestContext context, string name,
        string phone, DateTime? createdAt = null, string? email = null, string? whatsapp = null,
        string? photo = null)
    {
        await using var db = context.CreateDb();
        var person = new PersonEntity
        {
            PersonId = Guid.NewGuid(), DisplayName = name, PrimaryPhone = phone,
            CreatedAtUtc = createdAt ?? Now, PrimaryEmail = email, Whatsapp = whatsapp, PhotoUrl = photo
        };
        db.Persons.Add(person);
        await db.SaveChangesAsync();
        return person.PersonId;
    }

    private static async Task<Guid> SeedAccountAsync(ResidentsServiceTestContext context, Guid personId,
        byte status, bool mustChangePin = false, string? externalProvider = null,
        string? externalSubject = null, DateTime? lastLogin = null)
    {
        await using var db = context.CreateDb();
        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = status,
            MustChangePin = mustChangePin, ExternalProvider = externalProvider,
            ExternalSubject = externalSubject, LastLoginAtUtc = lastLogin,
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = Now
        };
        db.UserAccounts.Add(account);
        await db.SaveChangesAsync();
        return account.AccountId;
    }

    private static ApartmentOccupancyEntity Occupancy(string apartmentId, Guid personId) => new()
    {
        OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = apartmentId,
        PersonId = personId, ValidFromUtc = Now.AddDays(-1), RecordedAtUtc = Now.AddDays(-1)
    };
}
