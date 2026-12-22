using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

public class ResidentPhonePolicyTests
{
    private static AppDbContext CreateDb() =>
        new(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("resident-phone-" + Guid.NewGuid().ToString("N"))
            .Options);

    private static PersonEntity Person(string? phone, bool archived = false) => new()
    {
        PersonId = Guid.NewGuid(),
        DisplayName = "Person",
        PrimaryPhone = phone,
        IsArchived = archived,
        CreatedAtUtc = DateTime.UtcNow
    };

    private static void AssignRole(AppDbContext db, PersonEntity person, string roleKey)
    {
        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(),
            PersonId = person.PersonId,
            AccountStatus = 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.UserAccounts.Add(account);
        if (!db.RoleDefinitions.Local.Any(x => x.RoleKey == roleKey) &&
            !db.RoleDefinitions.Any(x => x.RoleKey == roleKey))
        {
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = roleKey, DisplayName = roleKey, IsActive = true
            });
        }
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = account.AccountId,
            RoleKey = roleKey,
            ScopeType = 2,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            GrantedAtUtc = DateTime.UtcNow
        });
    }

    [Fact]
    public async Task UnknownOrArchivedPerson_IsRejected()
    {
        await using var db = CreateDb();
        Assert.False(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, Guid.NewGuid()));

        var archived = Person("+201000000001", archived: true);
        db.Persons.Add(archived);
        await db.SaveChangesAsync();
        Assert.False(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, archived.PersonId));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("123")]
    [InlineData("abc")]
    [InlineData("123456789012345678")]
    public async Task MissingOrInvalidPhone_IsRejected(string? phone)
    {
        await using var db = CreateDb();
        var person = Person(phone);
        db.Persons.Add(person);
        await db.SaveChangesAsync();

        Assert.False(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, person.PersonId));
    }

    [Fact]
    public async Task UniqueValidPhone_IsAccepted()
    {
        await using var db = CreateDb();
        var person = Person("+201000000001");
        db.Persons.Add(person);
        await db.SaveChangesAsync();

        Assert.True(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, person.PersonId));
    }

    [Fact]
    public async Task SharedPhone_IsRejected()
    {
        await using var db = CreateDb();
        var first = Person("+201000000001");
        var second = Person("01000000001");
        db.Persons.AddRange(first, second);
        await db.SaveChangesAsync();

        Assert.False(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, first.PersonId));
    }

    [Fact]
    public async Task AdminOnlyDuplicate_DoesNotBlockAResidentPhone()
    {
        await using var db = CreateDb();
        var resident = Person("+201000000001");
        var adminOnly = Person("+201000000001");
        db.Persons.AddRange(resident, adminOnly);
        AssignRole(db, resident, "resident");
        AssignRole(db, adminOnly, "admin");
        await db.SaveChangesAsync();

        Assert.True(await ResidentPhonePolicy.IsUniqueForResidentAsync(db, resident.PersonId));
    }
}
