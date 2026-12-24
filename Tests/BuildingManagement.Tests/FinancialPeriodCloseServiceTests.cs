using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>Covers the production financial period close operation (finding DB11).</summary>
public sealed class FinancialPeriodCloseServiceTests
{
    private const string BuildingId = "B1";
    private static readonly DateTime Now = new(2026, 12, 24, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task CloseAsync_SetsCloseStampActorAndAuditEvent()
    {
        var (factory, periodId, actorId) = await SeedAsync();
        var service = new FinancialPeriodCloseService(factory, new FixedTimeProvider(Now));

        await service.CloseAsync(BuildingId, periodId, actorId, " Month-end close ");

        await using var db = factory.CreateDbContext();
        var period = await db.FinancialPeriods.SingleAsync();
        Assert.Equal(FinancialPeriodStatus.Closed, period.Status);
        Assert.Equal(Now, period.ClosedAtUtc);
        Assert.Equal(actorId, period.ClosedByAccountId);
        Assert.Equal("Month-end close", period.CloseReason);
        var audit = await db.AuditEvents.SingleAsync();
        Assert.Equal("FinancialPeriodClosed", audit.EventType);
        Assert.Equal(actorId, audit.ActorAccountId);
        Assert.Contains("2026-12", audit.SafeDetailsJson);
    }

    [Fact]
    public async Task CloseAsync_RejectsAlreadyClosedForeignAndUnknownPeriods()
    {
        var (factory, periodId, actorId) = await SeedAsync();
        var service = new FinancialPeriodCloseService(factory, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync("other-building", periodId, actorId));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, Guid.NewGuid(), actorId));

        await service.CloseAsync(BuildingId, periodId, actorId);
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, periodId, actorId));
        Assert.Contains("already closed", error.Message);
    }

    [Fact]
    public async Task CloseAsync_RejectsPendingDepositsAndUnfinishedLedgerTransactions()
    {
        var (factory, periodId, actorId) = await SeedAsync();
        var service = new FinancialPeriodCloseService(factory, new FixedTimeProvider(Now));

        await using (var db = factory.CreateDbContext())
        {
            db.PaymentDeposits.Add(new PaymentDepositEntity
            {
                PaymentDepositId = Guid.NewGuid(), BuildingId = BuildingId, PeriodId = periodId,
                ApartmentId = "A1", Amount = 10m, CurrencyCode = "EGP",
                Status = PaymentDepositStatus.Pending, SubmittedAtUtc = Now
            });
            await db.SaveChangesAsync();
        }
        var depositError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, periodId, actorId));
        Assert.Contains("pending deposits", depositError.Message);

        await using (var db = factory.CreateDbContext())
        {
            db.PaymentDeposits.RemoveRange(await db.PaymentDeposits.ToListAsync());
            db.LedgerTransactions.Add(new LedgerTransactionEntity
            {
                LedgerTransactionId = Guid.NewGuid(), BuildingId = BuildingId, PeriodId = periodId,
                Kind = LedgerTransactionKind.Deposit, Status = LedgerTransactionStatus.Draft,
                IdempotencyKey = "draft-1"
            });
            await db.SaveChangesAsync();
        }
        var ledgerError = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, periodId, actorId));
        Assert.Contains("ledger transactions", ledgerError.Message);

        await using var verify = factory.CreateDbContext();
        Assert.Equal(FinancialPeriodStatus.Open, (await verify.FinancialPeriods.SingleAsync()).Status);
        Assert.Empty(await verify.AuditEvents.ToListAsync());
    }

    [Fact]
    public async Task CloseAsync_ValidatesArgumentsAndActorAuthorization()
    {
        var (factory, periodId, actorId) = await SeedAsync();
        var service = new FinancialPeriodCloseService(factory, new FixedTimeProvider(Now));

        await Assert.ThrowsAsync<ArgumentException>(() => service.CloseAsync(" ", periodId, actorId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CloseAsync(BuildingId, Guid.Empty, actorId));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CloseAsync(BuildingId, periodId, Guid.Empty));
        await Assert.ThrowsAsync<ArgumentException>(() =>
            service.CloseAsync(BuildingId, periodId, actorId, new string('r', 501)));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, periodId, Guid.NewGuid()));

        await using (var db = factory.CreateDbContext())
        {
            var assignment = await db.UserRoleAssignments.SingleAsync();
            assignment.RevokedAtUtc = Now;
            await db.SaveChangesAsync();
        }
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CloseAsync(BuildingId, periodId, actorId));
    }

    [Fact]
    public async Task CloseAsync_AcceptsBuildingScopedAdminRole()
    {
        var (factory, periodId, actorId) = await SeedAsync();
        await using (var db = factory.CreateDbContext())
        {
            db.UserRoleAssignments.Single().RoleKey = "admin";
            await db.SaveChangesAsync();
        }
        var service = new FinancialPeriodCloseService(factory, new FixedTimeProvider(Now));

        await service.CloseAsync(BuildingId, periodId, actorId);

        await using var verify = factory.CreateDbContext();
        Assert.Equal(FinancialPeriodStatus.Closed, (await verify.FinancialPeriods.SingleAsync()).Status);
    }

    private static async Task<(TestContextFactory Factory, Guid PeriodId, Guid ActorId)> SeedAsync()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestContextFactory(options);
        var periodId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var personId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = periodId, BuildingId = BuildingId, PeriodKey = "2026-12",
            TimeZoneId = "Africa/Cairo", Status = FinancialPeriodStatus.Open,
            StartsAtUtc = Now.AddDays(-20), EndsAtUtc = Now.AddDays(10), CreatedAtUtc = Now.AddDays(-20)
        });
        db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Admin", CreatedAtUtc = Now });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = actorId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = "test", CreatedAtUtc = Now
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "building-admin", DisplayName = "Building Admin", IsActive = true
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = actorId, RoleKey = "building-admin",
            ScopeType = 1, ScopeBuildingId = BuildingId, ValidFromUtc = Now.AddDays(-1), GrantedAtUtc = Now
        });
        await db.SaveChangesAsync();
        return (factory, periodId, actorId);
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
