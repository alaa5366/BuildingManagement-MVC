using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the account branch of <see cref="IdentityLookupService.SearchAsync"/>: identifier and
/// e-mail matching, status/detail projection, active role collection, role filters, building
/// scoping, paging and empty pages.
/// </summary>
public sealed class IdentityLookupAccountCoverageS25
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
            .UseInMemoryDatabase("identity-lookup-account-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static IdentityLookupService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options));

    private static IdentityLookupQuery Query(
        string? term, string entity = "account", string? role = null, bool isSuperAdmin = true,
        string? buildingId = null, int page = 1, int pageSize = 20) =>
        new(term, entity, role, null, null, page, pageSize, isSuperAdmin, buildingId);

    private static PersonEntity Person(
        string name, string? phone = null, string? email = null, bool archived = false) => new()
        {
            PersonId = Guid.NewGuid(), DisplayName = name, PrimaryPhone = phone, PrimaryEmail = email,
            IsArchived = archived, CreatedAtUtc = DateTime.UtcNow
        };

    private static UserAccountEntity Account(
        Guid personId, byte status = 1, string? normalizedEmail = null) => new()
        {
            AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = status,
            NormalizedEmail = normalizedEmail, CreatedAtUtc = DateTime.UtcNow
        };

    private static UserRoleAssignmentEntity Assignment(
        Guid accountId, string role, string? buildingId = null,
        DateTime? validFrom = null, DateTime? validTo = null, DateTime? revoked = null) => new()
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = accountId, RoleKey = role,
            ScopeType = buildingId == null ? (byte)0 : (byte)1, ScopeBuildingId = buildingId,
            ValidFromUtc = validFrom ?? DateTime.UtcNow.AddDays(-1), ValidToUtc = validTo,
            RevokedAtUtc = revoked, GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
        };

    [Fact]
    public async Task AccountSearch_ByGuidMatchesAccountOrPersonIdentifier()
    {
        var options = CreateOptions();
        var personOne = Person("Guid One");
        var personTwo = Person("Guid Two");
        var accountOne = Account(personOne.PersonId);
        var accountTwo = Account(personTwo.PersonId);
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(personOne, personTwo);
            db.UserAccounts.AddRange(accountOne, accountTwo);
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var byAccount = await service.SearchAsync(Query(accountOne.AccountId.ToString("D")));
        var byPerson = await service.SearchAsync(Query(personTwo.PersonId.ToString("D")));

        Assert.Equal(accountOne.AccountId, Assert.Single(byAccount.Items).Id);
        Assert.Equal(accountTwo.AccountId, Assert.Single(byPerson.Items).Id);
    }

    [Fact]
    public async Task AccountSearch_MapsStatusAndDetail()
    {
        var options = CreateOptions();
        var alpha = Person("Status Alpha", phone: "0100", email: "person@example.invalid");
        var beta = Person("Status Beta");
        var gamma = Person("Status Gamma", email: "gamma@example.invalid");
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(alpha, beta, gamma);
            db.UserAccounts.AddRange(
                Account(alpha.PersonId, 1, "ALPHA@EXAMPLE.COM"),
                Account(beta.PersonId, 0),
                Account(gamma.PersonId, 2));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Status"));

        Assert.Equal(new[] { "Status Alpha", "Status Beta", "Status Gamma" },
            result.Items.Select(item => item.Label));
        Assert.Equal(new[] { "active", "pending", "inactive" }, result.Items.Select(item => item.Status));
        Assert.Equal("0100 · ALPHA@EXAMPLE.COM", result.Items[0].Detail);
        Assert.Equal("", result.Items[1].Detail);
        Assert.Equal("gamma@example.invalid", result.Items[2].Detail);
    }

    [Fact]
    public async Task AccountSearch_FiltersByKnownRolesIncludingAdminAliases()
    {
        var options = CreateOptions();
        var people = new[]
        {
            Person("Role Resident"), Person("Role Admin"), Person("Role BuildingAdmin"),
            Person("Role Super"), Person("Role None")
        };
        var roles = new[] { "resident", "admin", "building-admin", "superadmin" };
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(people);
            for (var i = 0; i < people.Length; i++)
            {
                var account = Account(people[i].PersonId);
                db.UserAccounts.Add(account);
                if (i < roles.Length) db.UserRoleAssignments.Add(Assignment(account.AccountId, roles[i]));
            }
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var admins = await service.SearchAsync(Query("Role", role: " Admin "));
        var resident = await service.SearchAsync(Query("Role", role: "resident"));
        var super = await service.SearchAsync(Query("Role", role: "superadmin"));
        var unknown = await service.SearchAsync(Query("Role", role: "owner"));

        Assert.Equal(new[] { "Role Admin", "Role BuildingAdmin" }, admins.Items.Select(item => item.Label));
        Assert.Equal("Role Resident", Assert.Single(resident.Items).Label);
        Assert.Equal("Role Super", Assert.Single(super.Items).Label);
        Assert.Equal(5, unknown.Items.Count);
    }

    [Fact]
    public async Task AccountSearch_NonSuperAdminIsScopedToActiveBuildingAssignments()
    {
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        var one = Person("Scope One");
        var two = Person("Scope Two");
        var three = Person("Scope Three");
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(one, two, three);
            var accountOne = Account(one.PersonId);
            var accountTwo = Account(two.PersonId);
            var accountThree = Account(three.PersonId);
            db.UserAccounts.AddRange(accountOne, accountTwo, accountThree);
            db.UserRoleAssignments.AddRange(
                Assignment(accountOne.AccountId, "resident", "B1"),
                Assignment(accountTwo.AccountId, "resident", "B2"),
                Assignment(accountThree.AccountId, "resident", "B1", validTo: now.AddMinutes(-1)));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(
            Query("Scope", isSuperAdmin: false, buildingId: "B1"));

        Assert.Equal("Scope One", Assert.Single(result.Items).Label);
    }

    [Fact]
    public async Task AccountSearch_ReturnsOrderedActiveRolesOnly()
    {
        var options = CreateOptions();
        var noRoles = Person("No Roles Account");
        var withRoles = Person("Roles Account");
        var now = DateTime.UtcNow;
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(noRoles, withRoles);
            var noRolesAccount = Account(noRoles.PersonId);
            var withRolesAccount = Account(withRoles.PersonId);
            db.UserAccounts.AddRange(noRolesAccount, withRolesAccount);
            db.UserRoleAssignments.AddRange(
                Assignment(withRolesAccount.AccountId, "resident"),
                Assignment(withRolesAccount.AccountId, "admin"),
                Assignment(withRolesAccount.AccountId, "superadmin", validTo: now.AddMinutes(-1)),
                Assignment(withRolesAccount.AccountId, "building-admin", revoked: now));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Account"));

        Assert.Equal(new[] { "No Roles Account", "Roles Account" }, result.Items.Select(item => item.Label));
        Assert.Empty(result.Items[0].Roles);
        Assert.Equal(new[] { "admin", "resident" }, result.Items[1].Roles);
    }

    [Fact]
    public async Task AccountSearch_PagesResultsAndReturnsOkForNoMatches()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            foreach (var name in new[] { "Page A", "Page B", "Page C" })
            {
                var person = Person(name);
                db.Persons.Add(person);
                db.UserAccounts.Add(Account(person.PersonId));
            }
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var first = await service.SearchAsync(Query("Page", pageSize: 2));
        var second = await service.SearchAsync(Query("Page", page: 2, pageSize: 2));
        var none = await service.SearchAsync(Query("zzzzzz"));

        Assert.Equal(2, first.Items.Count);
        Assert.True(first.HasMore);
        Assert.Equal("Page C", Assert.Single(second.Items).Label);
        Assert.False(second.HasMore);
        Assert.Equal(IdentityLookupOutcome.Ok, none.Outcome);
        Assert.Empty(none.Items);
        Assert.False(none.HasMore);
    }

    [Fact]
    public async Task AccountSearch_MatchesPersonContactFieldsAndNormalizedEmail()
    {
        var options = CreateOptions();
        var first = Person("Contact A", phone: "+20111", email: "acct-person@example.invalid");
        first.LegalName = "LegalAccount";
        var second = Person("Contact B");
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(first, second);
            db.UserAccounts.AddRange(
                Account(first.PersonId),
                Account(second.PersonId, normalizedEmail: "normalized@example.invalid"));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        Assert.Equal("Contact A", Assert.Single((await service.SearchAsync(Query("LegalAccount"))).Items).Label);
        Assert.Equal("Contact A", Assert.Single((await service.SearchAsync(Query("111"))).Items).Label);
        Assert.Equal("Contact A", Assert.Single((await service.SearchAsync(Query("acct-person@"))).Items).Label);
        Assert.Equal("Contact B", Assert.Single((await service.SearchAsync(Query("normalized@"))).Items).Label);
    }

    [Fact]
    public async Task AccountSearch_ExcludesArchivedPeople()
    {
        var options = CreateOptions();
        var visible = Person("Archive Visible");
        var hidden = Person("Archive Hidden", archived: true);
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(visible, hidden);
            db.UserAccounts.AddRange(Account(visible.PersonId), Account(hidden.PersonId));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Archive"));

        Assert.Equal("Archive Visible", Assert.Single(result.Items).Label);
    }
}
