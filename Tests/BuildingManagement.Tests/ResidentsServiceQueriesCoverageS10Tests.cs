using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the resident read paths of <see cref="ResidentsService"/>: id lookups, building and
/// apartment listings, registration candidates and the resident-to-view-model mapping rules.
/// </summary>
public sealed class ResidentsServiceQueriesCoverageS10Tests
{
    private static readonly DateTime Now = DateTime.UtcNow;

    [Fact]
    public async Task GetByIdAsync_ReturnsNull_ForMalformedOrUnknownId()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        Assert.Null(await context.Service.GetByIdAsync("nope"));
        Assert.Null(await context.Service.GetByIdAsync(Guid.NewGuid().ToString("D")));
    }

    [Fact]
    public async Task GetByIdAsync_MapsActiveBuildingWideAssignmentAndOwnerFields()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var occupancyId = Guid.NewGuid();
        var accountId = Guid.NewGuid();
        var recordedBy = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            var person = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Active Owner", PrimaryPhone = "+201000000001",
                Whatsapp = "+201000000002", PrimaryEmail = "owner@example.test"
            };
            seed.Persons.Add(person);
            seed.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId, PersonId = person.PersonId, AccountStatus = 1
            });
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = occupancyId, BuildingId = "b1", ApartmentId = "a1", PersonId = person.PersonId,
                OccupancyType = 1, IsPrimary = true, ValidFromUtc = Now.AddDays(-1),
                RecordedAtUtc = Now.AddDays(-1), RecordedByAccountId = recordedBy
            });
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = "resident",
                ScopeType = 1, ScopeBuildingId = "b1", ValidFromUtc = Now.AddDays(-1),
                GrantedAtUtc = Now.AddDays(-1)
            });
            await seed.SaveChangesAsync();
        }

        var resident = await context.Service.GetByIdAsync(occupancyId.ToString("D"));

        Assert.NotNull(resident);
        Assert.Equal(occupancyId.ToString("D"), resident!.Id);
        Assert.Equal(accountId.ToString("D"), resident.Uid);
        Assert.Equal((byte)1, resident.AccountStatus);
        Assert.Equal("Active Owner", resident.Name);
        Assert.Equal("+201000000001", resident.Phone);
        Assert.Equal("+201000000002", resident.Whatsapp);
        Assert.Equal("owner@example.test", resident.Email);
        Assert.True(resident.IsOwner);
        Assert.True(resident.IsPrimary);
        Assert.True(resident.IsActive);
        Assert.False(resident.IsDisabled);
        Assert.Equal("", resident.DisabledReason);
        Assert.Equal(recordedBy.ToString("D"), resident.CreatedBy);
    }

    [Fact]
    public async Task GetByBuildingAsync_MarksMissingOrInactiveAccountsAsDisabled()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b1", "a2");
        await context.SeedApartmentAsync("b1", "a3");
        await context.SeedApartmentAsync("b1", "a4");
        var pendingPersonId = Guid.NewGuid();
        var revokedAccountId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            // a1: active person with no login account at all.
            seed.Persons.Add(new PersonEntity { PersonId = pendingPersonId, DisplayName = "No Account" });
            seed.ApartmentOccupancies.Add(Occupancy("a1", pendingPersonId));

            // a2: account exists but has no resident assignment.
            var unassignedPerson = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "No Assignment" };
            seed.Persons.Add(unassignedPerson);
            seed.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = Guid.NewGuid(), PersonId = unassignedPerson.PersonId, AccountStatus = 1
            });
            seed.ApartmentOccupancies.Add(Occupancy("a2", unassignedPerson.PersonId));

            // a3: assignment exists but was revoked.
            var revokedPerson = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Revoked" };
            seed.Persons.Add(revokedPerson);
            seed.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = revokedAccountId, PersonId = revokedPerson.PersonId, AccountStatus = 1
            });
            seed.ApartmentOccupancies.Add(Occupancy("a3", revokedPerson.PersonId));
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = revokedAccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "a3",
                ValidFromUtc = Now.AddDays(-2), GrantedAtUtc = Now.AddDays(-2),
                RevokedAtUtc = Now.AddDays(-1)
            });

            // a4: account disabled by status.
            var disabledPerson = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Disabled" };
            seed.Persons.Add(disabledPerson);
            var disabledAccountId = Guid.NewGuid();
            seed.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = disabledAccountId, PersonId = disabledPerson.PersonId, AccountStatus = 3
            });
            seed.ApartmentOccupancies.Add(Occupancy("a4", disabledPerson.PersonId));
            seed.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = disabledAccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = "b1", ScopeApartmentId = "a4",
                ValidFromUtc = Now.AddDays(-2), GrantedAtUtc = Now.AddDays(-2)
            });
            await seed.SaveChangesAsync();
        }

        var residents = await context.Service.GetByBuildingAsync("b1");

        Assert.Equal(4, residents.Count);
        var noAccount = residents.Single(item => item.Name == "No Account");
        Assert.Equal("", noAccount.Uid);
        Assert.Null(noAccount.AccountStatus);
        Assert.False(noAccount.IsActive);
        Assert.True(noAccount.IsDisabled);
        Assert.Equal("Access is not active", noAccount.DisabledReason);
        Assert.All(residents, item => Assert.False(item.IsActive));
    }

    [Fact]
    public async Task GetByApartmentAsync_SkipsArchivedPeopleAndExpiredOccupancies()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            var archived = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Archived", IsArchived = true
            };
            var expired = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Expired" };
            seed.Persons.AddRange(archived, expired);
            seed.ApartmentOccupancies.AddRange(
                Occupancy("a1", archived.PersonId),
                new ApartmentOccupancyEntity
                {
                    OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a1",
                    PersonId = expired.PersonId, ValidFromUtc = Now.AddDays(-5),
                    ValidToUtc = Now.AddDays(-1), RecordedAtUtc = Now.AddDays(-5)
                });
            await seed.SaveChangesAsync();
        }

        Assert.Empty(await context.Service.GetByApartmentAsync("b1", "a1"));
    }

    [Fact]
    public async Task GetByIdAsync_ForExpiredOccupancy_ReportsDisabledWithoutAssignment()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        var occupancyId = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            var person = new PersonEntity { PersonId = Guid.NewGuid(), DisplayName = "Expired" };
            seed.Persons.Add(person);
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = occupancyId, BuildingId = "b1", ApartmentId = "a1",
                PersonId = person.PersonId, ValidFromUtc = Now.AddDays(-5), ValidToUtc = Now.AddDays(-1),
                RecordedAtUtc = Now.AddDays(-5)
            });
            await seed.SaveChangesAsync();
        }

        var resident = await context.Service.GetByIdAsync(occupancyId.ToString("D"));

        Assert.NotNull(resident);
        Assert.False(resident!.IsActive);
        Assert.True(resident.IsDisabled);
        Assert.Equal("Access is not active", resident.DisabledReason);
        Assert.Equal("system", resident.CreatedBy);
    }

    [Fact]
    public async Task GetPeopleForRegistrationAsync_ScopesByDefaultAndIncludesAllBuildingsOnRequest()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b2", "a2");
        var inBuilding = Guid.NewGuid();
        var otherBuilding = Guid.NewGuid();
        var archived = Guid.NewGuid();
        await using (var seed = context.CreateDb())
        {
            seed.Persons.AddRange(
                new PersonEntity { PersonId = inBuilding, DisplayName = "B In Building" },
                new PersonEntity { PersonId = otherBuilding, DisplayName = "A Other Building" },
                new PersonEntity { PersonId = archived, DisplayName = "0 Archived", IsArchived = true });
            seed.ApartmentOccupancies.AddRange(
                OccupancyAt("b1", "a1", inBuilding),
                OccupancyAt("b2", "a2", otherBuilding),
                OccupancyAt("b1", "a1", archived));
            await seed.SaveChangesAsync();
        }

        var scoped = await context.Service.GetPeopleForRegistrationAsync("b1");
        Assert.Equal(new[] { "B In Building" }, scoped.Select(item => item.DisplayName).ToArray());

        var all = await context.Service.GetPeopleForRegistrationAsync("b1", includeAllBuildings: true);
        Assert.Equal(new[] { "A Other Building", "B In Building" }, all.Select(item => item.DisplayName).ToArray());
    }

    private static ApartmentOccupancyEntity Occupancy(string apartmentId, Guid personId) => new()
    {
        OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = apartmentId,
        PersonId = personId, ValidFromUtc = Now.AddDays(-1), RecordedAtUtc = Now.AddDays(-1)
    };

    private static ApartmentOccupancyEntity OccupancyAt(string buildingId, string apartmentId, Guid personId) => new()
    {
        OccupancyId = Guid.NewGuid(), BuildingId = buildingId, ApartmentId = apartmentId,
        PersonId = personId, ValidFromUtc = Now.AddDays(-1), RecordedAtUtc = Now.AddDays(-1)
    };
}
