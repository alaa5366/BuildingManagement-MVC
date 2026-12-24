using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the signed Excel import provisioning in <see cref="ResidentsService"/>:
/// input validation, building/apartment/role guards and an administrator-only import.
/// </summary>
public sealed class ResidentsServiceImportCoverageS10Tests
{
    private static ImportedResidentAccount Account(string name = "Resident", string phone = "01000000001",
        string pin = "123456", bool admin = true, params string[] apartments) =>
        new(name, phone, pin, apartments, admin);

    [Fact]
    public async Task Import_MissingBuildingOrAccounts_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.CreateImportedAccountsAsync(" ", new[] { Account() }, "system"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", Array.Empty<ImportedResidentAccount>(), "system"));
    }

    [Theory]
    [InlineData("12345")]
    [InlineData("1234567890123")]
    [InlineData("12ab56")]
    public async Task Import_InvalidPin_Throws(string pin)
    {
        await using var context = new ResidentsServiceTestContext();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(pin: pin) }, "system"));
    }

    [Fact]
    public async Task Import_InvalidNameOrPhone_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(name: "A") }, "system"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(phone: "no-digits") }, "system"));
    }

    [Fact]
    public async Task Import_RequiresExactlyOneBuildingAdministrator()
    {
        await using var context = new ResidentsServiceTestContext();

        var none = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(admin: false) }, "system"));
        var two = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1",
                new[] { Account(admin: true), Account(name: "Second", phone: "01000000002", pin: "654321", admin: true) },
                "system"));

        Assert.Contains("Exactly one building administrator", none.Message);
        Assert.Contains("Exactly one building administrator", two.Message);
    }

    [Fact]
    public async Task Import_DuplicatePhoneAndPinCombination_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[]
            {
                Account(name: "One", admin: true, apartments: "a1"),
                Account(name: "Two", admin: false, apartments: "a2")
            }, "system"));

        Assert.Contains("Duplicate phone/PIN", error.Message);
    }

    [Fact]
    public async Task Import_ApartmentClaimedByTwoAccounts_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[]
            {
                Account(name: "One", phone: "01000000001", pin: "111111", admin: true, apartments: "a1"),
                Account(name: "Two", phone: "01000000002", pin: "222222", admin: false, apartments: "a1")
            }, "system"));

        Assert.Contains("only one imported resident account", error.Message);
    }

    [Fact]
    public async Task Import_UnknownBuilding_Throws()
    {
        await using var context = new ResidentsServiceTestContext();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("missing", new[] { Account() }, "system"));

        Assert.Equal("building-not-found", error.Message);
    }

    [Fact]
    public async Task Import_ApartmentFromAnotherBuilding_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync("b1", "a1");
        await context.SeedApartmentAsync("b2", "a2");

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(apartments: "a2") }, "system"));

        Assert.Contains("does not belong to the new building", error.Message);
    }

    [Fact]
    public async Task Import_ApartmentWithActiveResident_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            var personId = Guid.NewGuid();
            seed.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Existing" });
            seed.ApartmentOccupancies.Add(new ApartmentOccupancyEntity
            {
                OccupancyId = Guid.NewGuid(), BuildingId = "b1", ApartmentId = "a1", PersonId = personId,
                ValidFromUtc = DateTime.UtcNow.AddDays(-1), RecordedAtUtc = DateTime.UtcNow.AddDays(-1)
            });
            await seed.SaveChangesAsync();
        }

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(apartments: "a1") }, "system"));

        Assert.Contains("already has an active resident", error.Message);
    }

    [Fact]
    public async Task Import_WithoutRequiredActiveRole_Throws()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            context.Service.CreateImportedAccountsAsync("b1", new[] { Account(apartments: "a1") }, "system"));

        Assert.Contains("role is not active", error.Message);
    }

    [Fact]
    public async Task Import_AdministratorWithoutApartments_ProvisionsOnlyTheAdminRole()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            seed.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "building-admin", DisplayName = "Building Administrator",
                IsSystemRole = true, IsActive = true
            });
            await seed.SaveChangesAsync();
        }

        var created = await context.Service.CreateImportedAccountsAsync("b1",
            new[] { Account(admin: true) }, "system");

        Assert.Equal(1, created);
        await using var db = context.CreateDb();
        Assert.Single(await db.Persons.ToListAsync());
        Assert.Equal((byte)1, (await db.UserAccounts.SingleAsync()).AccountStatus);
        Assert.Single(await db.UserCredentials.ToListAsync());
        Assert.Empty(await db.ApartmentOccupancies.ToListAsync());
        var assignment = await db.UserRoleAssignments.SingleAsync();
        Assert.Equal("building-admin", assignment.RoleKey);
        Assert.Contains(await db.AuditEvents.ToListAsync(),
            item => item.EventType == "building.admin.excel_import.grant" && item.ResourceReference == "building-admin");
    }

    [Fact]
    public async Task Import_ResidentWithApartment_ProvisionsOccupancyScopeAndCredential()
    {
        await using var context = new ResidentsServiceTestContext();
        await context.SeedApartmentAsync();
        await using (var seed = context.CreateDb())
        {
            seed.RoleDefinitions.AddRange(
                new RoleDefinitionEntity
                {
                    RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true
                },
                new RoleDefinitionEntity
                {
                    RoleKey = "building-admin", DisplayName = "Building Administrator",
                    IsSystemRole = true, IsActive = true
                });
            await seed.SaveChangesAsync();
        }

        var created = await context.Service.CreateImportedAccountsAsync("b1",
            new[] { Account(admin: true, apartments: "a1") }, "system");

        Assert.Equal(1, created);
        await using var db = context.CreateDb();
        var occupancy = await db.ApartmentOccupancies.SingleAsync();
        Assert.Equal("a1", occupancy.ApartmentId);
        Assert.Equal(2, await db.UserRoleAssignments.CountAsync());
        Assert.Contains(await db.AuditEvents.ToListAsync(),
            item => item.EventType == "resident.excel_import.create" && item.ResourceReference == "a1");
    }
}
