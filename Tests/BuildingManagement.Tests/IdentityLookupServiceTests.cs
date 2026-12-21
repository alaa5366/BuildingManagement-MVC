using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

public class IdentityLookupServiceTests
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
            .UseInMemoryDatabase("identity-lookup-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static IdentityLookupService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options));

    private static IdentityLookupQuery Query(
        string? term, string entity = "account", string? role = "all", string? purpose = null,
        Guid? contextId = null, bool isSuperAdmin = true, string? buildingId = null) =>
        new(term, entity, role, purpose, contextId, 1, 20, isSuperAdmin, buildingId);

    private static PersonEntity Person(string name, string phone) => new()
    {
        PersonId = Guid.NewGuid(),
        DisplayName = name,
        PrimaryPhone = phone,
        IsArchived = false,
        CreatedAtUtc = DateTime.UtcNow
    };

    private static UserAccountEntity Account(Guid personId, byte status = 1) => new()
    {
        AccountId = Guid.NewGuid(),
        PersonId = personId,
        AccountStatus = status,
        CreatedAtUtc = DateTime.UtcNow
    };

    private static UserRoleAssignmentEntity Assignment(string accountId, string buildingId, string role = "resident") => new()
    {
        RoleAssignmentId = Guid.NewGuid(),
        AccountId = Guid.Parse(accountId),
        RoleKey = role,
        ScopeType = 2,
        ScopeBuildingId = buildingId,
        ValidFromUtc = DateTime.UtcNow.AddDays(-1),
        GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
    };

    [Fact]
    public async Task SearchAsync_ShortTerm_ReturnsEmptySearch()
    {
        var result = await CreateService(CreateOptions()).SearchAsync(Query("a"));

        Assert.Equal(IdentityLookupOutcome.EmptySearch, result.Outcome);
        Assert.Empty(result.Items);
        Assert.Equal(1, result.Page);
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task SearchAsync_UnsupportedEntity_ReturnsUnsupportedEntity()
    {
        var result = await CreateService(CreateOptions()).SearchAsync(Query("ali", entity: "spaceship"));

        Assert.Equal(IdentityLookupOutcome.UnsupportedEntity, result.Outcome);
    }

    [Fact]
    public async Task SearchAsync_TenantMemberWithoutContext_ReturnsTenantContextRequired()
    {
        var result = await CreateService(CreateOptions()).SearchAsync(
            Query("ali", purpose: "tenant-member"));

        Assert.Equal(IdentityLookupOutcome.TenantContextRequired, result.Outcome);
    }

    [Fact]
    public async Task SearchAsync_Person_FindsByName()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.Add(Person("Ali Hassan", "01000000001"));
            db.Persons.Add(Person("Mona Salem", "01000000002"));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Ali", entity: "person"));

        Assert.Equal(IdentityLookupOutcome.Ok, result.Outcome);
        var item = Assert.Single(result.Items);
        Assert.Equal("Ali Hassan", item.Label);
        Assert.Equal("person", item.Kind);
    }

    [Fact]
    public async Task SearchAsync_Account_IncludesActiveRoles()
    {
        var options = CreateOptions();
        string accountId;
        await using (var db = new AppDbContext(options))
        {
            var person = Person("Ali Hassan", "01000000001");
            var account = Account(person.PersonId);
            accountId = account.AccountId.ToString("D");
            db.Persons.Add(person);
            db.UserAccounts.Add(account);
            db.UserRoleAssignments.Add(Assignment(accountId, "B1"));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Ali"));

        var item = Assert.Single(result.Items);
        Assert.Equal("account", item.Kind);
        Assert.Contains("resident", item.Roles);
    }

    [Fact]
    public async Task SearchAsync_NonSuperAdmin_IsScopedToOwnBuilding()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            var personOne = Person("Ali One", "01000000001");
            var accountOne = Account(personOne.PersonId);
            var personTwo = Person("Ali Two", "01000000002");
            var accountTwo = Account(personTwo.PersonId);
            db.Persons.AddRange(personOne, personTwo);
            db.UserAccounts.AddRange(accountOne, accountTwo);
            db.UserRoleAssignments.AddRange(
                Assignment(accountOne.AccountId.ToString("D"), "B1"),
                Assignment(accountTwo.AccountId.ToString("D"), "B2"));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(
            Query("Ali", isSuperAdmin: false, buildingId: "B1"));

        var item = Assert.Single(result.Items);
        Assert.Equal("Ali One", item.Label);
    }
}
