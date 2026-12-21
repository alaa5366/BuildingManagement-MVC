using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace BuildingManagement.Tests;

/// <summary>
/// Documents the isolation and idempotency invariants of the financial core:
/// unique source keys in the schema, and rejection of cross-building identifiers.
/// </summary>
public class FinancialIsolationTests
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
            .UseInMemoryDatabase("finance-isolation-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static bool HasUniqueIndex(AppDbContext db, Type entity, params string[] columns)
    {
        var entityType = db.Model.FindEntityType(entity);
        return entityType!.GetIndexes().Any(index =>
            index.IsUnique &&
            index.Properties.Select(property => property.Name).SequenceEqual(columns));
    }

    [Fact]
    public void MoneyMovingTablesHaveUniqueSourceKeys()
    {
        using var db = new AppDbContext(CreateOptions());

        // Deposits: one row per submission command (double-submit protection).
        Assert.True(HasUniqueIndex(db, typeof(PaymentDepositEntity), "SourceSystem", "SourceKey"));
        // Ledger source links: one posting per business command.
        Assert.True(HasUniqueIndex(db, typeof(FinancialSourceLinkEntity), "SourceSystem", "SourceType", "SourceKey"));
        // Invoices: one immutable snapshot per apartment and month.
        Assert.True(HasUniqueIndex(db, typeof(InvoiceIssueEntity), "BuildingId", "ApartmentId", "MonthKey"));
    }

    [Fact]
    public async Task Invoice_ForAnApartmentOfAnotherBuilding_ReturnsNull()
    {
        var options = CreateOptions();
        await using (var db = new AppDbContext(options))
        {
            db.Buildings.AddRange(
                new BuildingEntity { Id = "B1", Name = "One", BuildingNumber = "BLD-001" },
                new BuildingEntity { Id = "B2", Name = "Two", BuildingNumber = "BLD-002" });
            db.Apartments.AddRange(
                new ApartmentEntity { BuildingId = "B1", Id = "A1", FloorId = "F1", Number = 1, Phone = "+201000000001" },
                new ApartmentEntity { BuildingId = "B2", Id = "A2", FloorId = "F2", Number = 2, Phone = "+201000000002" });
            await db.SaveChangesAsync();
        }

        var factory = new TestContextFactory(options);
        var service = new InvoiceService(factory, new TargetWalletReadService(factory));

        // Building B1 cannot produce an invoice for apartment A2, which belongs to B2.
        var invoice = await service.BuildInvoiceDataAsync("B1", "A2", "2026-01");

        Assert.Null(invoice);
    }

    [Fact]
    public async Task Deposit_CannotBeCreatedByAResidentAssignedToAnotherBuilding()
    {
        var options = CreateOptions();
        var now = DateTime.UtcNow;
        var periodId = Guid.NewGuid();
        var personId = Guid.NewGuid();
        var accountId = Guid.NewGuid();

        await using (var db = new AppDbContext(options))
        {
            db.Buildings.AddRange(
                new BuildingEntity { Id = "B1", Name = "One", BuildingNumber = "BLD-001" },
                new BuildingEntity { Id = "B2", Name = "Two", BuildingNumber = "BLD-002" });
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = "B1", Id = "A1", FloorId = "F1", Number = 1, Phone = "+201000000001"
            });
            db.FinancialPeriods.Add(new FinancialPeriodEntity
            {
                PeriodId = periodId,
                BuildingId = "B1",
                PeriodKey = now.ToString("yyyy-MM"),
                TimeZoneId = "UTC",
                Status = FinancialPeriodStatus.Open,
                StartsAtUtc = now.AddDays(-1),
                EndsAtUtc = now.AddDays(30),
                CreatedAtUtc = now
            });
            db.Persons.Add(new PersonEntity
            {
                PersonId = personId,
                DisplayName = "Scoped Resident",
                PrimaryPhone = "+201000000003",
                CreatedAtUtc = now
            });
            db.UserAccounts.Add(new UserAccountEntity
            {
                AccountId = accountId,
                PersonId = personId,
                AccountStatus = 1,
                SecurityStamp = Guid.NewGuid().ToString("N"),
                CreatedAtUtc = now
            });
            db.RoleDefinitions.Add(new RoleDefinitionEntity
            {
                RoleKey = "resident",
                DisplayName = "Resident",
                IsSystemRole = true,
                IsActive = true
            });
            // The resident is only assigned to B2/A2, never to B1/A1.
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(),
                AccountId = accountId,
                RoleKey = "resident",
                ScopeType = 2,
                ScopeBuildingId = "B2",
                ScopeApartmentId = "A2",
                ValidFromUtc = now.AddDays(-1),
                GrantedAtUtc = now
            });
            await db.SaveChangesAsync();
        }

        var service = new TargetDepositWorkflowService(new TestContextFactory(options), TimeProvider.System);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.CreatePendingAsync("B1", "A1", periodId, accountId, 100m));

        Assert.Contains("no active resident assignment", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
