using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the person branch of <see cref="IdentityLookupService.SearchAsync"/>: term trimming and
/// truncation, identifier and contact matching, occupancy scoping and historical purposes,
/// archived exclusion, projection fallbacks, paging and clamp bounds.
/// </summary>
public sealed class IdentityLookupPersonCoverageS25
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
            .UseInMemoryDatabase("identity-lookup-person-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static IdentityLookupService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestContextFactory(options));

    private static IdentityLookupQuery Query(
        string? term, string entity = "person", string? purpose = null, bool isSuperAdmin = true,
        string? buildingId = null, int page = 1, int pageSize = 20) =>
        new(term, entity, null, purpose, null, page, pageSize, isSuperAdmin, buildingId);

    private static PersonEntity Person(
        string name, string? phone = null, string? email = null, string? legalName = null,
        string? whatsapp = null, bool archived = false) => new()
        {
            PersonId = Guid.NewGuid(), DisplayName = name, PrimaryPhone = phone, PrimaryEmail = email,
            LegalName = legalName, Whatsapp = whatsapp, IsArchived = archived, CreatedAtUtc = DateTime.UtcNow
        };

    private static ApartmentOccupancyEntity Occupancy(
        Guid personId, string buildingId, DateTime validFromUtc, DateTime? validToUtc = null) => new()
        {
            OccupancyId = Guid.NewGuid(), BuildingId = buildingId, ApartmentId = "apt-1",
            PersonId = personId, OccupancyType = 1, IsPrimary = true,
            ValidFromUtc = validFromUtc, ValidToUtc = validToUtc, RecordedAtUtc = validFromUtc
        };

    [Fact]
    public async Task PersonSearch_UnsupportedEntity_ReturnsUnsupportedEntity()
    {
        var result = await CreateService(CreateOptions()).SearchAsync(Query("Ali", entity: "spaceship"));

        Assert.Equal(IdentityLookupOutcome.UnsupportedEntity, result.Outcome);
        Assert.Empty(result.Items);
        Assert.False(result.HasMore);
    }

    [Fact]
    public async Task PersonSearch_TrimsAndCapsTheTerm()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.Add(Person(new string('A', 130)));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var capped = await service.SearchAsync(Query("  " + new string('A', 130) + "  "));
        var tooShort = await service.SearchAsync(Query(" a "));

        Assert.Equal(IdentityLookupOutcome.Ok, capped.Outcome);
        Assert.Single(capped.Items);
        Assert.Equal(IdentityLookupOutcome.EmptySearch, tooShort.Outcome);
    }

    [Fact]
    public async Task PersonSearch_MatchesLegalNamePhoneAndEmail()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(
                Person("Display One", legalName: "Mahmoud Legal"),
                Person("Display Two", phone: "+201234567"),
                Person("Display Three", email: "look@example.invalid"));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        Assert.Equal("Display One", Assert.Single((await service.SearchAsync(Query("Mahmoud"))).Items).Label);
        Assert.Equal("Display Two", Assert.Single((await service.SearchAsync(Query("2345"))).Items).Label);
        Assert.Equal("Display Three", Assert.Single((await service.SearchAsync(Query("look@"))).Items).Label);
    }

    [Fact]
    public async Task PersonSearch_ByGuidMatchesTheIdentifierOnly()
    {
        var options = CreateOptions();
        var person = Person("Not The Guid");
        await using (var db = new AppDbContext(options))
        {
            db.Persons.Add(person);
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var found = await service.SearchAsync(Query(person.PersonId.ToString("D")));
        var missing = await service.SearchAsync(Query(Guid.NewGuid().ToString("D")));

        Assert.Equal(person.PersonId, Assert.Single(found.Items).Id);
        Assert.Empty(missing.Items);
    }

    [Fact]
    public async Task PersonSearch_NonSuperAdminRequiresActiveOccupancyUnlessRegisteringResident()
    {
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        var active = Person("Ali Active");
        var expired = Person("Ali Expired");
        var otherBuilding = Person("Ali Other");
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(active, expired, otherBuilding);
            db.ApartmentOccupancies.AddRange(
                Occupancy(active.PersonId, "B1", now.AddDays(-2)),
                Occupancy(expired.PersonId, "B1", now.AddDays(-30), now.AddDays(-1)),
                Occupancy(otherBuilding.PersonId, "B2", now.AddDays(-2)));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var activeOnly = await service.SearchAsync(
            Query("Ali", isSuperAdmin: false, buildingId: "B1"));
        var registration = await service.SearchAsync(
            Query("Ali", purpose: "resident-registration", isSuperAdmin: false, buildingId: "B1"));

        Assert.Equal(new[] { "Ali Active" }, activeOnly.Items.Select(item => item.Label));
        Assert.Equal(new[] { "Ali Active", "Ali Expired" }, registration.Items.Select(item => item.Label));
    }

    [Fact]
    public async Task PersonSearch_ExcludesArchivedPeople()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(Person("Archive Visible"), Person("Archive Hidden", archived: true));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Archive"));

        Assert.Equal("Archive Visible", Assert.Single(result.Items).Label);
    }

    [Fact]
    public async Task PersonSearch_ProjectsContactFallbacks()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(
                Person("Detail A", phone: "0100", email: "a@example.invalid", whatsapp: "0111"),
                Person("Detail B", email: "b@example.invalid"),
                Person("Detail C"));
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options).SearchAsync(Query("Detail"));

        Assert.Equal(3, result.Items.Count);
        var first = result.Items[0];
        Assert.Equal("0100", first.Detail);
        Assert.Equal("0100", first.Phone);
        Assert.Equal("0111", first.Whatsapp);
        Assert.Equal("a@example.invalid", first.Email);
        var second = result.Items[1];
        Assert.Equal("b@example.invalid", second.Detail);
        Assert.Equal("", second.Phone);
        var third = result.Items[2];
        Assert.Equal("", third.Detail);
        Assert.Equal("", third.Email);
    }

    [Fact]
    public async Task PersonSearch_PagesResultsAndReportsHasMore()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Persons.AddRange(Person("Page A"), Person("Page B"), Person("Page C"));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var first = await service.SearchAsync(Query("Page", page: 1, pageSize: 2));
        var second = await service.SearchAsync(Query("Page", page: 2, pageSize: 2));
        var third = await service.SearchAsync(Query("Page", page: 3, pageSize: 2));

        Assert.Equal(new[] { "Page A", "Page B" }, first.Items.Select(item => item.Label));
        Assert.True(first.HasMore);
        Assert.Equal("Page C", Assert.Single(second.Items).Label);
        Assert.False(second.HasMore);
        Assert.Empty(third.Items);
    }

    [Fact]
    public async Task PersonSearch_ClampsPageAndPageSize()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            for (var i = 0; i < 51; i++)
                db.Persons.Add(Person($"Clamp {i:D2}"));
            await db.SaveChangesAsync();
        }
        var service = CreateService(options);

        var low = await service.SearchAsync(Query("Clamp", page: 0, pageSize: 0));
        var high = await service.SearchAsync(Query("Clamp", pageSize: 500));
        var beyond = await service.SearchAsync(Query("Clamp", page: 10_500));

        Assert.Equal(1, low.Page);
        Assert.Single(low.Items);
        Assert.True(low.HasMore);
        Assert.Equal(50, high.Items.Count);
        Assert.True(high.HasMore);
        Assert.Equal(10_000, beyond.Page);
        Assert.Empty(beyond.Items);
        Assert.False(beyond.HasMore);
    }
}
