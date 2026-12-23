using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the evidence-backed apartment ownership service: request validation,
/// overlap/share invariants, persistence and the audit event.
/// </summary>
public sealed class ApartmentOwnershipServiceTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 10, 0, 0, DateTimeKind.Utc);
    private const string BuildingId = "B1";
    private const string ApartmentId = "A1";

    private readonly DbContextOptions<AppDbContext> _options;
    private readonly ApartmentOwnershipService _service;
    private readonly Guid _person1 = Guid.NewGuid();
    private readonly Guid _person2 = Guid.NewGuid();
    private readonly Guid _actorAccountId = Guid.NewGuid();

    public ApartmentOwnershipServiceTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("ownership-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _service = new ApartmentOwnershipService(new TestDbContextFactory(_options), new FixedTimeProvider(Now));
    }

    private async Task SeedApartmentAsync(bool withActor = true)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "F1", Label = "Ground", SortOrder = 0 });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = ApartmentId, FloorId = "F1", Number = 1
        });
        db.Persons.AddRange(
            new PersonEntity { PersonId = _person1, DisplayName = "Owner One", CreatedAtUtc = Now },
            new PersonEntity { PersonId = _person2, DisplayName = "Owner Two", CreatedAtUtc = Now });
        if (withActor)
        {
            var person = new PersonEntity
            {
                PersonId = Guid.NewGuid(), DisplayName = "Actor", CreatedAtUtc = Now
            };
            db.Persons.Add(person);
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = _actorAccountId, PersonId = person.PersonId, AccountStatus = 1,
                SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = Now
            });
        }
        await db.SaveChangesAsync();
    }

    private RecordOwnershipPeriodRequest Request(params OwnershipShareInput[] owners) => new(
        BuildingId: BuildingId,
        ApartmentId: ApartmentId,
        ValidFromUtc: Now.AddDays(-1),
        ValidToUtc: null,
        CompletenessStatus: OwnershipCompletenessStatus.Unknown,
        CompletenessVerifiedAtUtc: null,
        CompletenessVerifiedByAccountId: null,
        RecordSource: OwnershipRecordSource.Human,
        RecordedByAccountId: _actorAccountId,
        Owners: owners);

    private static OwnershipShareInput Share(Guid personId, decimal percent) =>
        new(personId, percent, "Deed 123", Notes: null);

    [Fact]
    public async Task RecordPeriod_ForAnUnknownApartment_Throws()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.RecordPeriodAsync(Request(Share(_person1, 100m))));
    }

    [Fact]
    public async Task RecordPeriod_WithoutOwners_ThrowsArgument()
    {
        await SeedApartmentAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _service.RecordPeriodAsync(Request()));
    }

    [Fact]
    public async Task RecordPeriod_WithVerifiedCompletenessBelowOneHundredPercent_Throws()
    {
        await SeedApartmentAsync();
        var request = Request(Share(_person1, 90m)) with
        {
            CompletenessStatus = OwnershipCompletenessStatus.CompleteVerified,
            CompletenessVerifiedAtUtc = Now.AddHours(-1),
            CompletenessVerifiedByAccountId = _actorAccountId
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.RecordPeriodAsync(request));
    }

    [Fact]
    public async Task RecordPeriod_PersistsTheSharesAndTheAuditEvent()
    {
        await SeedApartmentAsync();

        var ids = await _service.RecordPeriodAsync(
            Request(Share(_person1, 60m), Share(_person2, 40m)));

        Assert.Equal(2, ids.Count);
        await using var db = new AppDbContext(_options);
        var rows = await db.ApartmentOwnerships.OrderBy(item => item.OwnershipSharePercent).ToListAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(40m, rows[0].OwnershipSharePercent);
        Assert.Equal(60m, rows[1].OwnershipSharePercent);
        Assert.All(rows, row => Assert.Equal("Deed 123", row.EvidenceReference));
        var audit = Assert.Single(await db.AuditEvents.ToListAsync());
        Assert.Equal("ownership.period.recorded", audit.EventType);
    }

    [Fact]
    public async Task RecordPeriod_WithAnOverlappingPerson_Throws()
    {
        await SeedApartmentAsync();
        await _service.RecordPeriodAsync(Request(Share(_person1, 50m)));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.RecordPeriodAsync(Request(Share(_person1, 50m))));
    }

    [Fact]
    public async Task RecordPeriod_WhenClosingRowsWithoutAReason_ThrowsArgument()
    {
        await SeedApartmentAsync();

        await Assert.ThrowsAsync<ArgumentException>(() => _service.RecordPeriodAsync(
            Request(Share(_person1, 50m)) with { CloseExistingOwnershipIds = [Guid.NewGuid()] }));
    }

    [Fact]
    public async Task RecordPeriod_WithAnUnknownActorAccount_Throws()
    {
        await SeedApartmentAsync(withActor: false);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            _service.RecordPeriodAsync(Request(Share(_person1, 100m))));
    }

    private sealed class FixedTimeProvider(DateTime utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(utcNow, TimeSpan.Zero);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
