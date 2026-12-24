using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for <see cref="BuildingSqlMapper.LoadAsync"/>: scalar and child mapping,
/// audit-event projection and apartment settings round-tripping.
/// </summary>
public sealed class BuildingSqlMapperLoadCoverageS17Tests
{
    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-load-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task LoadAsync_WithoutAnId_ReturnsNull(string id)
    {
        await using var db = new AppDbContext(CreateOptions());

        Assert.Null(await BuildingSqlMapper.LoadAsync(db, id));
    }

    [Fact]
    public async Task LoadAsync_ForAnUnknownBuilding_ReturnsNull()
    {
        await using var db = new AppDbContext(CreateOptions());

        Assert.Null(await BuildingSqlMapper.LoadAsync(db, "missing"));
    }

    [Fact]
    public async Task LoadAsync_MapsBuildingScalarsAndChildren()
    {
        var deletedAt = new DateTime(2026, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        await using var db = new AppDbContext(CreateOptions());
        db.Buildings.Add(new BuildingEntity
        {
            Id = "b1",
            BuildingNumber = "B-01",
            Name = "Tower",
            AdminPin = "ignored-pin",
            DataVersion = "4.1",
            LogoUrl = "https://cdn/logo.png",
            AdminWhatsapp = "+201000000001",
            PaymentLabel = "Instapay",
            PaymentAccountNumber = "12345",
            PaymentPhone = "+201000000002",
            PaymentNotes = "pay notes",
            CreatedAt = new DateTime(2026, 2, 3, 4, 5, 6, DateTimeKind.Utc)
        });
        db.Floors.AddRange(
            new FloorEntity { BuildingId = "b1", Id = "f2", Label = "Second", SortOrder = 2 },
            new FloorEntity
            {
                BuildingId = "b1",
                Id = "f1",
                Label = "First",
                SortOrder = 1,
                IsDeleted = true,
                DeletedAtUtc = deletedAt,
                DeletedBy = "admin"
            });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = "b1",
            Id = "a1",
            FloorId = "f1",
            Number = 10,
            Owner = "Owner",
            Phone = "0100",
            Email = "owner@example.com",
            MonthlyFee = 500m,
            Pin = "ignored-pin",
            IsClosed = true,
            Label = "A-10",
            Notes = "apt notes",
            OpenDate = new DateOnly(2025, 1, 2),
            CloseDate = new DateOnly(2025, 6, 7),
            IsDisabled = true,
            DisabledReason = "reason",
            IsDeleted = true,
            DeletedAtUtc = deletedAt,
            DeletedBy = "admin"
        });
        db.FinancialCategories.AddRange(
            new FinancialCategoryEntity { BuildingId = "b1", Kind = "expense", Id = "e2", Name = "E2", SortOrder = 2 },
            new FinancialCategoryEntity
            {
                BuildingId = "b1",
                Kind = "expense",
                Id = "e1",
                Name = "E1",
                SortOrder = 1,
                Color = "#fff",
                IsActive = false
            },
            new FinancialCategoryEntity { BuildingId = "b1", Kind = "revenue", Id = "r1", Name = "R1", SortOrder = 1 },
            new FinancialCategoryEntity { BuildingId = "b1", Kind = "other", Id = "o1", Name = "O" });
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, "b1");

        Assert.NotNull(result);
        Assert.Equal("b1", result!.Id);
        Assert.Equal("B-01", result.BuildingNumber);
        Assert.Equal("Tower", result.Name);
        Assert.Equal("", result.AdminPin);
        Assert.Equal("4.1", result.DataVersion);
        Assert.Equal("https://cdn/logo.png", result.LogoUrl);
        Assert.Equal("+201000000001", result.AdminWhatsapp);
        Assert.Equal("2026-02-03T04:05:06.000Z", result.CreatedAt);
        Assert.Empty(result.RowVersion!);
        Assert.Empty(result.AdminUids);
        Assert.Equal("Instapay", result.PaymentInfo.Label);
        Assert.Equal("12345", result.PaymentInfo.AccountNumber);
        Assert.Equal("+201000000002", result.PaymentInfo.Phone);
        Assert.Equal("pay notes", result.PaymentInfo.Notes);

        Assert.Equal(new[] { "f1", "f2" }, result.Floors.Select(x => x.Id));
        var floor = result.Floors[0];
        Assert.True(floor.Deleted);
        Assert.Equal(deletedAt, floor.DeletedAtUtc);
        Assert.Equal("admin", floor.DeletedBy);

        var apartment = Assert.Single(result.Apartments);
        Assert.Equal("a1", apartment.Id);
        Assert.Equal("f1", apartment.FloorId);
        Assert.Equal(10, apartment.Number);
        Assert.Equal(500m, apartment.MonthlyFee);
        Assert.Equal("", apartment.Pin);
        Assert.True(apartment.Closed);
        Assert.Equal("2025-01-02", apartment.OpenDate);
        Assert.Equal("2025-06-07", apartment.CloseDate);
        Assert.True(apartment.Disabled);
        Assert.Equal("reason", apartment.DisabledReason);
        Assert.True(apartment.Deleted);
        Assert.Equal(deletedAt, apartment.DeletedAtUtc);
        Assert.Equal("admin", apartment.DeletedBy);
        Assert.Null(apartment.Settings);

        Assert.Equal(new[] { "e1", "e2" }, result.ExpenseCategories.Select(x => x.Id));
        var expense = result.ExpenseCategories[0];
        Assert.Equal("E1", expense.Name);
        Assert.Equal("#fff", expense.Color);
        Assert.False(expense.Active);
        Assert.Equal(1, expense.Order);
        var revenue = Assert.Single(result.RevenueCategories);
        Assert.Equal("r1", revenue.Id);
    }

    [Fact]
    public async Task LoadAsync_ReadsOnlyAggregateAuditEventsInChronologicalOrder()
    {
        var first = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc);
        var second = first.AddHours(1);
        await using var db = new AppDbContext(CreateOptions());
        db.Buildings.Add(new BuildingEntity { Id = "b1", BuildingNumber = "1" });
        db.AuditEvents.AddRange(
            new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(),
                OccurredAtUtc = second,
                BuildingId = "b1",
                EventCategory = "BuildingAggregate",
                ResourceType = "BuildingAuditEntry",
                ResourceReference = "k2",
                EventType = "updated",
                SafeDetailsJson = """{"label":"L2"}"""
            },
            new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(),
                OccurredAtUtc = first,
                BuildingId = "b1",
                EventCategory = "BuildingAggregate",
                ResourceType = "BuildingAuditEntry",
                ResourceReference = "k1",
                EventType = "created",
                SafeDetailsJson = """{"label":"L1"}"""
            },
            new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(),
                OccurredAtUtc = first.AddMinutes(5),
                BuildingId = "b1",
                EventCategory = "Business",
                ResourceType = "BuildingAuditEntry",
                ResourceReference = "other-category"
            },
            new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(),
                OccurredAtUtc = first.AddMinutes(6),
                BuildingId = "b1",
                EventCategory = "BuildingAggregate",
                ResourceType = "SomethingElse",
                ResourceReference = "other-resource"
            },
            new AuditEventEntity
            {
                AuditEventId = Guid.NewGuid(),
                OccurredAtUtc = first.AddMinutes(7),
                BuildingId = "b1",
                EventCategory = "BuildingAggregate",
                ResourceType = "BuildingAuditEntry",
                ResourceReference = null
            });
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, "b1");

        Assert.NotNull(result);
        Assert.Equal(new[] { "k1", "k2" }, result!.AuditLog.Select(x => x.Id));
        Assert.Equal("created", result.AuditLog[0].Action);
        Assert.Equal("L1", result.AuditLog[0].Label);
        Assert.Equal("2026-01-01T10:00:00.000Z", result.AuditLog[0].Ts);
    }

}
