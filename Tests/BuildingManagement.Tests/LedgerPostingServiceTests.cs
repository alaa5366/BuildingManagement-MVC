using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

public sealed class LedgerPostingServiceTests
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";
    private static readonly DateTime Now = new(2026, 12, 22, 10, 0, 0, DateTimeKind.Utc);
    private static readonly Guid PeriodId = Guid.NewGuid();

    [Fact]
    public async Task PostAsync_PersistsTheTransactionAndItsEntries()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        await SeedApartmentAsync(factory, ApartmentId);
        var service = CreateService(factory);

        var transactionId = await service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit,
            "idem-1", Guid.NewGuid(), " actor ", " reason ",
            new[]
            {
                new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 100m, "egp", " note "),
                new LedgerPostingLine(ApartmentId, LedgerEntryKind.MonthlyCharge, -40m, "EGP")
            },
            "system", "type", "key");

        await using var db = await factory.CreateDbContextAsync();
        var transaction = await db.LedgerTransactions.SingleAsync();
        Assert.Equal(transactionId, transaction.LedgerTransactionId);
        Assert.Equal(LedgerTransactionStatus.Posted, transaction.Status);
        Assert.Equal("actor", transaction.ActorReference);
        Assert.Equal("reason", transaction.Reason);
        Assert.Equal("system", transaction.SourceSystem);
        var entries = await db.LedgerEntries.OrderBy(item => item.SignedAmount).ToListAsync();
        Assert.Equal(2, entries.Count);
        Assert.All(entries, entry =>
        {
            Assert.Equal(transactionId, entry.LedgerTransactionId);
            Assert.Equal("EGP", entry.CurrencyCode);
            Assert.Equal(Now, entry.EffectiveAtUtc);
            Assert.Equal(Now, entry.CreatedAtUtc);
        });
        Assert.Equal("note", entries.Single(entry => entry.SignedAmount == 100m).Description);
        Assert.Null(entries.Single(entry => entry.SignedAmount == -40m).Description);
    }

    [Fact]
    public async Task PostAsync_UsesExplicitEffectiveTimestampsWhenProvided()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        await SeedApartmentAsync(factory, ApartmentId);
        var effective = Now.AddDays(-2);

        await CreateService(factory).PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Revenue,
            "idem-1", null, null, null,
            new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.RevenueAllocation, 5m, EffectiveAtUtc: effective) });

        await using var db = await factory.CreateDbContextAsync();
        Assert.Equal(effective, (await db.LedgerEntries.SingleAsync()).EffectiveAtUtc);
    }

    [Fact]
    public async Task PostAsync_ReplaysTheSameIdempotencyKeyWithoutDuplicating()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        await SeedApartmentAsync(factory, ApartmentId);
        var service = CreateService(factory);
        var lines = new[]
        {
            new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 100m, "EGP", "note", Now.AddDays(-1)),
            new LedgerPostingLine(ApartmentId, LedgerEntryKind.MonthlyCharge, -100m, "EGP", null, Now.AddDays(-1))
        };

        var first = await service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit,
            "idem-1", null, null, null, lines);
        var second = await service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit,
            "idem-1", null, null, null, lines);

        Assert.Equal(first, second);
        await using var db = await factory.CreateDbContextAsync();
        Assert.Single(await db.LedgerTransactions.ToListAsync());
        Assert.Equal(2, await db.LedgerEntries.CountAsync());
    }

    [Fact]
    public async Task PostAsync_RejectsReusedKeysWithDifferentPayloads()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        await SeedApartmentAsync(factory, ApartmentId);
        var service = CreateService(factory);
        await service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit, "idem-1",
            null, null, null, new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 10m) });

        var payloadError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit, "idem-1",
                null, null, null, new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 11m) }));
        Assert.Contains("different ledger payload", payloadError.Message);

        var postingError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Expense, "idem-1",
                null, null, null, new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 10m) }));
        Assert.Contains("different posting", postingError.Message);
    }

    [Fact]
    public async Task PostAsync_RejectsMissingOrForeignPeriods()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        var service = CreateService(factory);

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(BuildingId,
            Guid.NewGuid(), LedgerTransactionKind.Deposit, "idem-1", null, null, null,
            new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) }));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync("other-building",
            PeriodId, LedgerTransactionKind.Deposit, "idem-1", null, null, null,
            new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) }));
    }

    [Fact]
    public async Task PostAsync_RejectsClosedPeriods()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory, FinancialPeriodStatus.Closed);
        await SeedApartmentAsync(factory, ApartmentId);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(factory)
            .PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit, "idem-1", null, null, null,
                new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) }));
        Assert.Contains("closed financial period", error.Message);
    }

    [Fact]
    public async Task PostAsync_RejectsApartmentsOutsideTheBuilding()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CreateService(factory)
            .PostAsync(BuildingId, PeriodId, LedgerTransactionKind.Deposit, "idem-1", null, null, null,
                new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) }));
        Assert.Contains("apartment in the target building", error.Message);
    }

    [Fact]
    public async Task PostAsync_RejectsEntriesOutsideThePeriod()
    {
        var factory = CreateFactory();
        await SeedPeriodAsync(factory);
        await SeedApartmentAsync(factory, ApartmentId);
        var service = CreateService(factory);
        var lines = new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) };

        var before = Now.AddDays(-30);
        await using (var db = await factory.CreateDbContextAsync())
        {
            (await db.FinancialPeriods.SingleAsync()).StartsAtUtc = Now.AddDays(1);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem-1", null, null, null, lines));

        await using (var db = await factory.CreateDbContextAsync())
        {
            var period = await db.FinancialPeriods.SingleAsync();
            period.StartsAtUtc = before;
            period.EndsAtUtc = Now.AddDays(-1);
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem-2", null, null, null, lines));
    }

    [Fact]
    public async Task PostAsync_ValidatesArgumentsBeforeTouchingTheDatabase()
    {
        var service = CreateService(CreateFactory());
        var validLines = new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m) };
        var utcLine = new[] { new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, EffectiveAtUtc: Now) };
        var localLine = new[]
        {
            new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m,
                EffectiveAtUtc: new DateTime(2026, 12, 20, 0, 0, 0, DateTimeKind.Local))
        };

        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(" ", PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, validLines));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(new string('b', 65), PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, validLines));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, " ", null, null, null, validLines));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, new string('k', 129), null, null, null, validLines));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, Array.Empty<LedgerPostingLine>()));

        foreach (var line in new[]
                 {
                     new LedgerPostingLine("", LedgerEntryKind.Deposit, 1m),
                     new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 0m),
                     new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, "EG"),
                     new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, "E1P"),
                     new LedgerPostingLine(new string('a', 65), LedgerEntryKind.Deposit, 1m),
                     new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, Description: new string('d', 501))
                 })
        {
            await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
                LedgerTransactionKind.Deposit, "idem", null, null, null, new[] { line }));
        }

        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, new[]
            {
                new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, "EGP"),
                new LedgerPostingLine(ApartmentId, LedgerEntryKind.Deposit, 1m, "USD")
            }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, localLine));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, new[] { utcLine[0], validLines[0] }));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, validLines, sourceSystem: "system"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, validLines,
            sourceSystem: new string('s', 81), sourceType: "type", sourceKey: "key"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, null, validLines,
            sourceSystem: "system", sourceType: "type", sourceKey: new string('k', 257)));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, new string('a', 129), null, validLines));
        await Assert.ThrowsAsync<ArgumentException>(() => service.PostAsync(BuildingId, PeriodId,
            LedgerTransactionKind.Deposit, "idem", null, null, new string('r', 1001), validLines));
    }

    [Fact]
    public async Task GetApartmentBalanceAsync_SumsOnlyPostedEntriesForTheApartmentAndCurrency()
    {
        var factory = CreateFactory();
        var postedId = Guid.NewGuid();
        var cancelledId = Guid.NewGuid();
        await using (var db = await factory.CreateDbContextAsync())
        {
            db.LedgerTransactions.Add(new LedgerTransactionEntity
            {
                LedgerTransactionId = postedId, BuildingId = BuildingId, PeriodId = PeriodId,
                Status = LedgerTransactionStatus.Posted, IdempotencyKey = "posted"
            });
            db.LedgerTransactions.Add(new LedgerTransactionEntity
            {
                LedgerTransactionId = cancelledId, BuildingId = BuildingId, PeriodId = PeriodId,
                Status = LedgerTransactionStatus.Cancelled, IdempotencyKey = "cancelled"
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = postedId, BuildingId = BuildingId,
                ApartmentId = ApartmentId, SignedAmount = 120m, CurrencyCode = "EGP"
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = postedId, BuildingId = BuildingId,
                ApartmentId = ApartmentId, SignedAmount = -20m, CurrencyCode = "EGP"
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = cancelledId, BuildingId = BuildingId,
                ApartmentId = ApartmentId, SignedAmount = 999m, CurrencyCode = "EGP"
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = postedId, BuildingId = BuildingId,
                ApartmentId = ApartmentId, SignedAmount = 50m, CurrencyCode = "USD"
            });
            db.LedgerEntries.Add(new LedgerEntryEntity
            {
                LedgerEntryId = Guid.NewGuid(), LedgerTransactionId = postedId, BuildingId = BuildingId,
                ApartmentId = "other-apt", SignedAmount = 70m, CurrencyCode = "EGP"
            });
            await db.SaveChangesAsync();
        }
        var service = CreateService(factory);

        Assert.Equal(100m, await service.GetApartmentBalanceAsync(BuildingId, ApartmentId));
        Assert.Equal(100m, await service.GetApartmentBalanceAsync(BuildingId, ApartmentId, "egp"));
        Assert.Equal(50m, await service.GetApartmentBalanceAsync(BuildingId, ApartmentId, "USD"));
        Assert.Equal(0m, await service.GetApartmentBalanceAsync(BuildingId, "unknown-apt"));
    }

    [Fact]
    public async Task GetApartmentBalanceAsync_HandlesEmptyAndInvalidArguments()
    {
        var service = CreateService(CreateFactory());

        Assert.Equal(0m, await service.GetApartmentBalanceAsync("", ApartmentId));
        Assert.Equal(0m, await service.GetApartmentBalanceAsync(BuildingId, " "));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetApartmentBalanceAsync(BuildingId, ApartmentId, "EU"));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.GetApartmentBalanceAsync(BuildingId, ApartmentId, "E1P"));
    }

    private static LedgerPostingService CreateService(IDbContextFactory<AppDbContext> factory) =>
        new(factory, new FixedTimeProvider(new DateTimeOffset(Now)));

    private static async Task SeedPeriodAsync(
        IDbContextFactory<AppDbContext> factory, FinancialPeriodStatus status = FinancialPeriodStatus.Open)
    {
        await using var db = await factory.CreateDbContextAsync();
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = PeriodId, BuildingId = BuildingId, PeriodKey = "2026-12",
            TimeZoneId = "Africa/Cairo", Status = status,
            StartsAtUtc = Now.AddDays(-10), EndsAtUtc = Now.AddDays(20),
            CreatedAtUtc = Now.AddDays(-10)
        });
        await db.SaveChangesAsync();
    }

    private static async Task SeedApartmentAsync(IDbContextFactory<AppDbContext> factory, string apartmentId)
    {
        await using var db = await factory.CreateDbContextAsync();
        if (!await db.Buildings.AnyAsync(item => item.Id == BuildingId))
            db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity { BuildingId = BuildingId, Id = apartmentId });
        await db.SaveChangesAsync();
    }

    private static IDbContextFactory<AppDbContext> CreateFactory()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new TestDbContextFactory(options);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
