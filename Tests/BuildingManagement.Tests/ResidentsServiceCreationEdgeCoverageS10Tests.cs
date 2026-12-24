using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the remaining <see cref="ResidentsService.CreateAsync"/> paths: canonical identity
/// selection for a shared phone, profile backfill for a reused person, closed-account
/// re-enrollment and role validation.
/// </summary>
public sealed class ResidentsServiceCreationEdgeCoverageS10Tests
{
    [Fact]
    public async Task CreateAsync_MultiplePhoneMatches_ReusesCanonicalPerson()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var canonicalId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            var canonical = new PersonEntity
            {
                PersonId = canonicalId, DisplayName = "Canonical", PrimaryPhone = "+201000000009",
                CreatedAtUtc = DateTime.UtcNow.AddDays(-2)
            };
            var duplicate = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Duplicate", PrimaryPhone = "01000000009",
                CreatedAtUtc = DateTime.UtcNow.AddDays(-1)
            };
            seed.Persons.AddRange(canonical, duplicate);
            seed.UserAccounts.AddRange(
                new UserAccountEntity
                {
                    AccountId = Guid.NewGuid(), PersonId = canonical.PersonId, AccountStatus = 1,
                    SecurityStamp = Guid.NewGuid().ToString("N")
                },
                new UserAccountEntity
                {
                    AccountId = Guid.NewGuid(), PersonId = duplicate.PersonId, AccountStatus = 0,
                    SecurityStamp = Guid.NewGuid().ToString("N")
                });
            await seed.SaveChangesAsync();
        }

        await context.Service.CreateAsync("b1", "a1", "New Label", "01000000009", "01000000009", null,
            true, true, "system", allowCrossBuildingReuse: true);

        await using var db = context.CreateDb();
        Assert.Equal(canonicalId, (await db.ApartmentOccupancies.SingleAsync()).PersonId);
    }

    [Fact]
    public async Task CreateAsync_ExistingPerson_BackfillsMissingProfileFields()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Incomplete" });
            await seed.SaveChangesAsync();
        }

        await context.Service.CreateAsync("b1", "a1", "Incomplete", "01001234567", "01009999999",
            "filled@example.test", true, false, "system", existingPersonId: personId,
            allowCrossBuildingReuse: true);

        await using var db = context.CreateDb();
        var person = await db.Persons.SingleAsync();
        Assert.Equal("+201001234567", person.PrimaryPhone);
        Assert.Equal("+201009999999", person.Whatsapp);
        Assert.Equal("filled@example.test", person.PrimaryEmail);
        Assert.NotNull(person.UpdatedAtUtc);
    }

    [Fact]
    public async Task CreateAsync_ClosedAccount_RequiresNewEnrollment()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system");
        Guid personId;
        await using (var seed = context.CreateDb())
        {
            personId = (await seed.Persons.SingleAsync()).PersonId;
            var account = await seed.UserAccounts.SingleAsync();
            account.AccountStatus = 3;
            seed.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = account.AccountId, CredentialType = 0,
                CredentialHash = "hash", HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = DateTime.UtcNow
            });
            await seed.SaveChangesAsync();
        }

        await context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null,
            true, true, "system", existingPersonId: personId);

        await using var db = context.CreateDb();
        var reopened = await db.UserAccounts.SingleAsync();
        Assert.Equal((byte)0, reopened.AccountStatus);
        Assert.True(reopened.MustChangePin);
        Assert.NotNull((await db.UserCredentials.SingleAsync()).RevokedAtUtc);
    }

    [Fact]
    public async Task CreateAsync_WithInactiveResidentRole_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            seed.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = false
            });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateAsync("b1", "a1", "Ali", "01001234567", "01001234567", null, true, true, "system"));

        Assert.Equal("resident-role-inactive", error.Message);
    }
}
