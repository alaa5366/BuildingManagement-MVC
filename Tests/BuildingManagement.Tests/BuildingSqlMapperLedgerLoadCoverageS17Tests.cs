using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for the finance half of <see cref="BuildingSqlMapper.LoadAsync"/>: posted
/// ledger transactions become monthly expense/revenue/wallet rows and deposits map by status.
/// </summary>
public sealed class BuildingSqlMapperLedgerLoadCoverageS17Tests
{
    private const string BuildingId = "b1";

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-ledger-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    [Fact]
    public async Task LoadAsync_BuildsMonthlyViewsFromPostedLedgerTransactions()
    {
        await using var db = new AppDbContext(CreateOptions());
        var periodId = Guid.NewGuid();
        var invalidPeriodId = Guid.NewGuid();
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, BuildingNumber = "1" });
        db.FinancialPeriods.AddRange(
            new FinancialPeriodEntity { PeriodId = periodId, BuildingId = BuildingId, PeriodKey = "2026-10" },
            new FinancialPeriodEntity { PeriodId = invalidPeriodId, BuildingId = BuildingId, PeriodKey = "2026-13" });

        var expenseId = Guid.NewGuid();
        var revenueId = Guid.NewGuid();
        var reversalId = Guid.NewGuid();
        var unknownReversalId = Guid.NewGuid();
        var walletId = Guid.NewGuid();
        var noEntriesId = Guid.NewGuid();
        var invalidMonthId = Guid.NewGuid();
        var unknownPeriodId = Guid.NewGuid();
        var draftId = Guid.NewGuid();
        var createdAt = new DateTime(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
        db.LedgerTransactions.AddRange(
            Transaction(expenseId, periodId, LedgerTransactionKind.Expense, createdAt, "Repair"),
            Transaction(revenueId, periodId, LedgerTransactionKind.Revenue, createdAt.AddHours(1), null),
            Transaction(reversalId, periodId, LedgerTransactionKind.Reversal, createdAt.AddHours(2), null,
                reverses: expenseId),
            Transaction(unknownReversalId, periodId, LedgerTransactionKind.Reversal, createdAt.AddHours(3), "orphan",
                reverses: Guid.NewGuid()),
            Transaction(walletId, periodId, LedgerTransactionKind.WalletAdjustment, createdAt.AddHours(4), "Adjust",
                actor: "admin"),
            Transaction(noEntriesId, periodId, LedgerTransactionKind.Expense, createdAt.AddHours(5), "empty"),
            Transaction(invalidMonthId, invalidPeriodId, LedgerTransactionKind.Expense, createdAt.AddHours(6), "bad month"),
            Transaction(unknownPeriodId, Guid.NewGuid(), LedgerTransactionKind.Expense, createdAt.AddHours(7), "no period"),
            Transaction(draftId, periodId, LedgerTransactionKind.Expense, createdAt.AddHours(8), "draft",
                status: LedgerTransactionStatus.Draft));

        db.LedgerEntries.AddRange(
            Entry(expenseId, periodId, "a1", -100m, createdAt.AddDays(2)),
            Entry(expenseId, periodId, "a2", -50m, createdAt.AddDays(1)),
            Entry(revenueId, periodId, "a1", 200m, createdAt.AddDays(4)),
            Entry(reversalId, periodId, "a1", 150m, createdAt.AddDays(5)),
            Entry(unknownReversalId, periodId, "a1", 10m, createdAt.AddDays(5)),
            Entry(walletId, periodId, "a1", 30m, createdAt.AddDays(6)),
            Entry(walletId, periodId, "a2", -10m, createdAt.AddDays(6)),
            Entry(invalidMonthId, invalidPeriodId, "a1", 99m, createdAt.AddDays(7)),
            Entry(unknownPeriodId, Guid.NewGuid(), "a1", 99m, createdAt.AddDays(8)),
            Entry(draftId, periodId, "a1", 99m, createdAt.AddDays(9)));
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, BuildingId);

        Assert.NotNull(result);
        var month = Assert.Single(result!.Months).Value;

        Assert.Equal(2, month.Expenses.Count);
        var expense = Assert.Single(month.Expenses, x => x.Id == expenseId.ToString("N"));
        Assert.Equal(150m, expense.Amount);
        Assert.Equal("2026-10-02", expense.Date);
        Assert.Equal("Repair", expense.Note);
        var reversal = Assert.Single(month.Expenses, x => x.Id == reversalId.ToString("N"));
        Assert.Equal(-150m, reversal.Amount);
        Assert.Equal("Reversal: Expense reversal", reversal.Note);

        var revenue = Assert.Single(month.Revenues);
        Assert.Equal(200m, revenue.Amount);
        Assert.Equal("Revenue", revenue.Note);
        Assert.Equal("2026-10-05", revenue.Date);

        Assert.Equal(2, result.WalletAdjustments.Count);
        var wallet = Assert.Single(result.WalletAdjustments, x => x.AptId == "a1");
        Assert.Equal(walletId.ToString("N") + "-a1", wallet.Id);
        Assert.Equal(30m, wallet.Amount);
        Assert.Equal("Adjust", wallet.Reason);
        Assert.Equal("2026-10", wallet.MonthKey);
        Assert.Equal("admin", wallet.CreatedBy);
        Assert.Equal("2026-10-01T12:00:00.000Z", wallet.CreatedAt);
        Assert.Equal(-10m, Assert.Single(result.WalletAdjustments, x => x.AptId == "a2").Amount);
    }

    [Fact]
    public async Task LoadAsync_MapsDepositStatusesAndSkipsDepositsWithoutAKnownPeriod()
    {
        await using var db = new AppDbContext(CreateOptions());
        var periodId = Guid.NewGuid();
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, BuildingNumber = "1" });
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = periodId, BuildingId = BuildingId, PeriodKey = "2026-10"
        });
        var submitted = new DateTime(2026, 10, 2, 9, 30, 15, DateTimeKind.Utc);
        db.PaymentDeposits.AddRange(
            Deposit(periodId, PaymentDepositStatus.Pending, submitted, "note"),
            Deposit(periodId, PaymentDepositStatus.Confirmed, submitted.AddMinutes(1), "confirmed-note"),
            Deposit(periodId, PaymentDepositStatus.Cancelled, submitted.AddMinutes(2), null),
            Deposit(periodId, PaymentDepositStatus.Reversed, submitted.AddMinutes(3), null),
            Deposit(periodId, (PaymentDepositStatus)9, submitted.AddMinutes(4), null),
            Deposit(Guid.NewGuid(), PaymentDepositStatus.Pending, submitted.AddMinutes(5), "unknown period"));
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, BuildingId);

        Assert.NotNull(result);
        var deposits = Assert.Single(result!.Months).Value.Deposits;
        Assert.Equal(5, deposits.Count);
        Assert.Equal(
            new[] { "pending", "confirmed", "cancelled", "reversed", "pending" },
            deposits.Select(x => x.Status));
        Assert.All(deposits, x => Assert.Equal("system", x.CreatedBy));
        Assert.All(deposits, x => Assert.Equal(100m, x.Amount));
        Assert.All(deposits, x => Assert.Equal("a1", x.AptId));
        Assert.Equal("2026-10-02T09:30:15.000Z", deposits[0].CreatedAt);
        Assert.Equal("", deposits[4].Note);
        Assert.Equal("note", deposits[0].Note);
        Assert.Equal(32, deposits[0].Id.Length);
    }

    private static LedgerTransactionEntity Transaction(
        Guid id, Guid periodId, LedgerTransactionKind kind, DateTime createdAt, string? reason,
        LedgerTransactionStatus status = LedgerTransactionStatus.Posted,
        Guid? reverses = null, string? actor = null) => new()
    {
        LedgerTransactionId = id,
        PeriodId = periodId,
        BuildingId = BuildingId,
        Kind = kind,
        Status = status,
        IdempotencyKey = id.ToString("N"),
        CreatedAtUtc = createdAt,
        PostedAtUtc = status == LedgerTransactionStatus.Posted ? createdAt : null,
        Reason = reason,
        ReversesTransactionId = reverses,
        ActorReference = actor
    };

    private static LedgerEntryEntity Entry(
        Guid transactionId, Guid periodId, string apartmentId, decimal amount, DateTime effective) => new()
    {
        LedgerEntryId = Guid.NewGuid(),
        LedgerTransactionId = transactionId,
        PeriodId = periodId,
        BuildingId = BuildingId,
        ApartmentId = apartmentId,
        EntryKind = LedgerEntryKind.WalletAdjustment,
        SignedAmount = amount,
        EffectiveAtUtc = effective,
        CreatedAtUtc = effective
    };

    private static PaymentDepositEntity Deposit(
        Guid periodId, PaymentDepositStatus status, DateTime submitted, string? note) => new()
    {
        PaymentDepositId = Guid.NewGuid(),
        PeriodId = periodId,
        BuildingId = BuildingId,
        ApartmentId = "a1",
        Amount = 100m,
        Status = status,
        SubmittedAtUtc = submitted,
        Note = note,
        SourceSystem = "system"
    };
}
