using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the guard rails and credential handling of <see cref="ResidentsService.CreateAsync"/>:
/// apartment and person validation, cross-building reuse, initial PIN issuance and primary
/// occupancy replacement.
/// </summary>
public sealed class ResidentsServiceCreationCoverageS10Tests
{
    private static Task<Guid> Create(ResidentsServiceTestContext context, string apartment = "a1",
        string name = "Ali", string phone = "01001234567", Guid? existingPersonId = null,
        Guid? registrationPersonId = null, bool allowCrossBuildingReuse = false, string? initialPin = null) =>
        context.Service.CreateAsync("b1", apartment, name, phone, phone, null, true, true, "system",
            existingPersonId, registrationPersonId: registrationPersonId,
            allowCrossBuildingReuse: allowCrossBuildingReuse, initialPin: initialPin);

    [Fact]
    public async Task CreateAsync_UnknownApartment_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Create(context, apartment: "missing"));
        Assert.Equal("apartment-not-found", error.Message);
    }

    [Fact]
    public async Task CreateAsync_ShortNameForNewPerson_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => Create(context, name: "A"));
    }

    [Fact]
    public async Task CreateAsync_ArchivedExistingPerson_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Archived", IsArchived = true });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(context, existingPersonId: personId));
        Assert.Equal("resident-person-not-found", error.Message);
    }

    [Fact]
    public async Task CreateAsync_ExistingPersonOutsideBuilding_ThrowsUnlessCrossBuildingReuseAllowed()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b2", "a2");
        var personId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Elsewhere" });
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b2", ApartmentId = "a2",
                PersonId = personId, ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(context, existingPersonId: personId));
        Assert.Equal("resident-person-outside-building-scope", error.Message);

        var occupancyId = await Create(context, existingPersonId: personId, allowCrossBuildingReuse: true);
        Assert.NotEqual(Guid.Empty, occupancyId);
    }

    [Fact]
    public async Task CreateAsync_RegistrationPerson_ValidatesArchiveAndBuildingScope()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b2", "a2");
        var archivedId = Guid.NewGuid();
        var elsewhereId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.AddRange(
                new PersonEntity { PersonId = archivedId, DisplayName = "Archived", IsArchived = true },
                new PersonEntity { PersonId = elsewhereId, DisplayName = "Elsewhere" });
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b2", ApartmentId = "a2",
                PersonId = elsewhereId, ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow
            });
            await seed.SaveChangesAsync();
        }

        var archived = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(context, registrationPersonId: archivedId));
        Assert.Equal("resident-person-archived", archived.Message);

        var outside = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Create(context, registrationPersonId: elsewhereId));
        Assert.Equal("resident-person-outside-building-scope", outside.Message);

        var allowed = await Create(context, registrationPersonId: elsewhereId, allowCrossBuildingReuse: true);
        Assert.NotEqual(Guid.Empty, allowed);
    }

    [Fact]
    public async Task CreateAsync_PhoneMatchOutsideBuilding_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b2", "a2");
        await using (var seed = context.CreateDb())
        {
            seed.Persons.Add(new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Elsewhere", PrimaryPhone = "+201001234567"
            });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Create(context));
        Assert.Equal("resident-person-outside-building-scope", error.Message);
    }

    [Fact]
    public async Task CreateAsync_InvalidInitialPin_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => Create(context, initialPin: "12ab34"));
        await Assert.ThrowsAsync<ArgumentException>(() => Create(context, initialPin: "12345"));
    }

    [Fact]
    public async Task CreateAsync_InitialPin_IssuesCredentialAndActivatesAccount()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await Create(context, initialPin: "123456");

        await using var db = context.CreateDb();
        var account = await db.UserAccounts.SingleAsync();
        Assert.Equal((byte)1, account.AccountStatus);
        Assert.True(account.MustChangePin);
        var credential = await db.UserCredentials.SingleAsync();
        Assert.True(new BcryptPasswordHasher().VerifyPin("123456", credential.CredentialHash));
        Assert.Contains(await db.AuditEvents.ToListAsync(),
            item => item.EventType == "resident.account.initial-pin.issue");
    }

    [Fact]
    public async Task CreateAsync_InitialPin_DoesNotReplaceAnExistingCredential()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await Create(context);
        Guid personId;
        string originalHash;
        await using (var seed = context.CreateDb())
        {
            personId = (await seed.Persons.SingleAsync()).PersonId;
            var accountId = (await seed.UserAccounts.SingleAsync()).AccountId;
            originalHash = new BcryptPasswordHasher().HashPin("111111");
            seed.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = accountId, CredentialType = 0,
                CredentialHash = originalHash, HashAlgorithm = "BCrypt.Net-Next", CreatedAtUtc = DateTime.UtcNow
            });
            await seed.SaveChangesAsync();
        }

        await Create(context, existingPersonId: personId, initialPin: "654321");

        await using var db = context.CreateDb();
        Assert.Equal(originalHash, (await db.UserCredentials.SingleAsync()).CredentialHash);
    }

    [Fact]
    public async Task CreateAsync_NewPrimaryOccupancy_ClearsExistingPrimaryInTheApartment()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        await Create(context, phone: "01000000001");
        await Create(context, phone: "01000000002");

        await using var db = context.CreateDb();
        var occupancies = await db.ApartmentOccupancies.OrderBy(item => item.ValidFromUtc).ToListAsync();
        Assert.Equal(2, occupancies.Count);
        Assert.Single(occupancies.Where(item => item.IsPrimary).ToList());
    }
}
