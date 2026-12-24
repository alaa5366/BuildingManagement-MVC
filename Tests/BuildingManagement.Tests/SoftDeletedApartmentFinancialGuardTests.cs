using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// Regression coverage for the financial soft-delete guards (finding DB10) and the documented
/// single-sided ledger contract (finding F1): soft-deleted apartments must never receive deposits,
/// adjustments, ledger postings or expense/revenue allocations.
/// </summary>
public sealed class SoftDeletedApartmentFinancialGuardTests
{
    private const string BuildingId = "B1";
    private const string DeletedApartmentId = "A-deleted";
    private const string ActiveApartmentId = "A-active";

    [Fact]
    public async Task LedgerPostingService_RejectsDeletedApartmentsAndAcceptsActiveOnes()
    {
        var factory = await SeedAsync(includeRoleDefinitions: false);
        var service = new LedgerPostingService(factory, TimeProvider.System);
        var periodId = await factory.GetPeriodIdAsync();
        var lines = new[]
        {
            new LedgerPostingLine(DeletedApartmentId, LedgerEntryKind.Deposit, 10m)
        };

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.PostAsync(
            BuildingId, periodId, LedgerTransactionKind.Deposit, "idem-deleted",
            null, null, null, lines));

        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.LedgerTransactions.ToListAsync());

        // Single-sided postings on active apartments are valid (F1 contract).
        await service.PostAsync(BuildingId, periodId, LedgerTransactionKind.Deposit, "idem-active",
            null, null, null, new[]
            {
                new LedgerPostingLine(ActiveApartmentId, LedgerEntryKind.Deposit, 10m)
            });
        Assert.Equal(10m, await service.GetApartmentBalanceAsync(BuildingId, ActiveApartmentId));
    }

    [Fact]
    public async Task DepositWorkflow_RejectsDeletedApartments()
    {
        var factory = await SeedAsync(includeRoleDefinitions: true);
        var service = new TargetDepositWorkflowService(factory, TimeProvider.System);
        var periodId = await factory.GetPeriodIdAsync();
        var actorId = await factory.GetActorIdAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.CreatePendingAsync(
            BuildingId, DeletedApartmentId, periodId, actorId, 25m));

        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.PaymentDeposits.ToListAsync());
    }

    [Fact]
    public async Task AdjustmentWorkflow_RejectsDeletedApartments()
    {
        var factory = await SeedAsync(includeRoleDefinitions: true);
        var service = new TargetWalletAdjustmentWorkflowService(factory, TimeProvider.System);
        var actorId = await factory.GetActorIdAsync();
        var periodKey = DateTime.UtcNow.ToString("yyyy-MM");

        await Assert.ThrowsAsync<InvalidOperationException>(() => service.AddAsync(
            BuildingId, DeletedApartmentId, periodKey, actorId, -5m, "Soft-deleted apartment",
            Guid.NewGuid().ToString("D")));

        await using var verify = factory.CreateDbContext();
        Assert.Empty(await verify.LedgerTransactions.ToListAsync());
    }

    [Fact]
    public async Task ExpenseRevenueWorkflow_ExcludesDeletedApartmentsFromAllocations()
    {
        var factory = await SeedAsync(includeRoleDefinitions: true);
        var service = new TargetExpenseRevenueWorkflowService(factory, TimeProvider.System);
        var actorId = await factory.GetActorIdAsync();
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        var month = localNow.ToString("yyyy-MM");
        var date = localNow.ToString("yyyy-MM-dd");

        await service.AddRevenueAsync(BuildingId, month, "C-REV", "Shared refund",
            9m, date, Guid.NewGuid(), actorId);

        await using var verify = factory.CreateDbContext();
        var entries = await verify.LedgerEntries.ToListAsync();
        Assert.Single(entries);
        Assert.Equal(ActiveApartmentId, entries[0].ApartmentId);
        Assert.Equal(9m, entries[0].SignedAmount);
    }

    private static async Task<FinancialTestContextFactory> SeedAsync(bool includeRoleDefinitions)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new FinancialTestContextFactory(options);
        var zone = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
        var localNow = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
        var now = DateTime.UtcNow;
        var monthStart = TimeZoneInfo.ConvertTimeToUtc(
            new DateTime(localNow.Year, localNow.Month, 1, 0, 0, 0, DateTimeKind.Unspecified), zone);
        var actorId = Guid.NewGuid();
        var personId = Guid.NewGuid();

        await using var db = factory.CreateDbContext();
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = factory.PeriodId,
            BuildingId = BuildingId,
            PeriodKey = now.ToString("yyyy-MM"),
            TimeZoneId = "Africa/Cairo",
            Status = FinancialPeriodStatus.Open,
            StartsAtUtc = monthStart,
            EndsAtUtc = monthStart.AddMonths(1),
            CreatedAtUtc = now
        });
        db.Apartments.AddRange(
            new ApartmentEntity
            {
                BuildingId = BuildingId, Id = DeletedApartmentId, FloorId = "F1", Number = 1, IsDeleted = true
            },
            new ApartmentEntity
            {
                BuildingId = BuildingId, Id = ActiveApartmentId, FloorId = "F1", Number = 2
            });
        db.BuildingSettings.Add(new BuildingSettingsEntity { BuildingId = BuildingId, Currency = "EGP" });
        db.FinancialCategories.Add(new FinancialCategoryEntity
        {
            BuildingId = BuildingId, Id = "C-REV", Kind = "revenue", Name = "Revenue", IsActive = true
        });
        if (includeRoleDefinitions)
        {
            db.Persons.Add(new PersonEntity { PersonId = personId, DisplayName = "Actor", CreatedAtUtc = now });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = actorId, PersonId = personId, AccountStatus = 1,
                SecurityStamp = "test", CreatedAtUtc = now
            });
            db.RoleDefinitions.AddRange(
                new RoleDefinitionEntity { RoleKey = "resident", DisplayName = "Resident", IsActive = true },
                new RoleDefinitionEntity { RoleKey = "building-admin", DisplayName = "Building Admin", IsActive = true });
            db.UserRoleAssignments.AddRange(
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = actorId, RoleKey = "resident",
                    ScopeType = 1, ScopeBuildingId = BuildingId, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now
                },
                new UserRoleAssignmentEntity
                {
                    RoleAssignmentId = Guid.NewGuid(), AccountId = actorId, RoleKey = "building-admin",
                    ScopeType = 1, ScopeBuildingId = BuildingId, ValidFromUtc = now.AddDays(-1), GrantedAtUtc = now
                });
        }
        await db.SaveChangesAsync();
        return factory;
    }

    private sealed class FinancialTestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        internal Guid PeriodId { get; } = Guid.NewGuid();

        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));

        internal async Task<Guid> GetPeriodIdAsync()
        {
            await using var db = CreateDbContext();
            return (await db.FinancialPeriods.SingleAsync()).PeriodId;
        }

        internal async Task<Guid> GetActorIdAsync()
        {
            await using var db = CreateDbContext();
            return (await db.UserAccounts.SingleAsync()).AccountId;
        }
    }
}
