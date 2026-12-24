using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for the insert side of <see cref="BuildingSqlMapper.SaveAsync"/>:
/// new aggregates, skipped child rows, column-length clamping and a load round-trip.
/// </summary>
public sealed class BuildingSqlMapperSaveCoverageS17Tests
{
    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-save-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    [Fact]
    public async Task SaveAsync_Throws_WhenBuildingIdIsMissing()
    {
        await using var db = new AppDbContext(CreateOptions());

        await Assert.ThrowsAsync<ArgumentException>(() => BuildingSqlMapper.SaveAsync(db, new Building()));
    }

    [Fact]
    public async Task SaveAsync_CreatesBuildingAndChildrenAndReportsSkippedRows()
    {
        await using var db = new AppDbContext(CreateOptions());
        var src = new Building
        {
            Id = "b1",
            BuildingNumber = "B-01",
            Name = "Tower",
            DataVersion = "4.2",
            LogoUrl = "https://logo",
            AdminWhatsapp = "+2010",
            CreatedAt = "2026-05-06T07:08:09.123Z",
            AdminUids = { "uid-1" },
            PaymentInfo = new PaymentInfo
            {
                Label = "Instapay", AccountNumber = "123", Phone = "0100", Notes = "n"
            },
            Floors =
            {
                new Floor { Id = "f1", Label = "Ground", Order = 1 },
                new Floor { Id = "", Label = "No id" },
                new Floor { Id = "f1", Label = "Duplicate" }
            },
            Apartments =
            {
                new Apartment { Id = "a1", FloorId = "f1", Number = 1, MonthlyFee = 100.555m, Owner = "Owner" },
                new Apartment { Id = "", Number = 2 },
                new Apartment { Id = "a2", FloorId = "missing", Number = 3 },
                new Apartment { Id = "a3", FloorId = "f1", Number = 1 },
                new Apartment { Id = "a4", FloorId = "f1", Number = 4, MonthlyFee = -5m, OpenDate = "not-a-date", CloseDate = "also-bad" }
            },
            ExpenseCategories =
            {
                new FinancialCategory { Id = "e1", Name = "Expense" },
                new FinancialCategory { Id = "" }
            },
            RevenueCategories =
            {
                new FinancialCategory { Id = "r1", Name = "Revenue", Active = false, Order = 2, Color = "#0f0" }
            }
        };

        var warnings = await BuildingSqlMapper.SaveAsync(db, src);

        var stored = await db.Buildings.SingleAsync();
        Assert.Equal("B-01", stored.BuildingNumber);
        Assert.Equal("Tower", stored.Name);
        Assert.Equal("", stored.AdminPin);
        Assert.Equal("4.2", stored.DataVersion);
        Assert.Equal("https://logo", stored.LogoUrl);
        Assert.Equal("+2010", stored.AdminWhatsapp);
        Assert.Equal(new DateTime(2026, 5, 6, 7, 8, 9, DateTimeKind.Utc), stored.CreatedAt);
        Assert.Equal("Instapay", stored.PaymentLabel);
        Assert.Equal("123", stored.PaymentAccountNumber);
        Assert.Equal("0100", stored.PaymentPhone);
        Assert.Equal("n", stored.PaymentNotes);

        Assert.Equal("f1", Assert.Single(db.Floors).Id);
        Assert.Equal(100.56m, (await db.Apartments.SingleAsync(x => x.Id == "a1")).MonthlyFee);
        var negativeFee = await db.Apartments.SingleAsync(x => x.Id == "a4");
        Assert.Equal(0m, negativeFee.MonthlyFee);
        Assert.Null(negativeFee.OpenDate);
        Assert.Null(negativeFee.CloseDate);
        Assert.Equal(2, await db.Apartments.CountAsync());
        Assert.Equal(2, await db.FinancialCategories.CountAsync());

        Assert.Contains(warnings, w => w.Contains("administrator", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.StartsWith("floors:", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.StartsWith("شقة بدون Id", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("missing", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("a3", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.Contains("رسوم سالبة", StringComparison.Ordinal));
        Assert.Contains(warnings, w => w.StartsWith("فئة expense بدون Id", StringComparison.Ordinal));
    }

    [Fact]
    public async Task SaveAsync_WithNullCollectionsAndEmptyTimestamp_UsesDefaults()
    {
        await using var db = new AppDbContext(CreateOptions());
        var src = new Building
        {
            Id = "b1",
            CreatedAt = "",
            PaymentInfo = null!,
            Floors = null!,
            Apartments = null!,
            ExpenseCategories = null!,
            RevenueCategories = null!,
            AdminUids = null!
        };
        var before = DateTime.UtcNow.AddSeconds(-5);

        var warnings = await BuildingSqlMapper.SaveAsync(db, src);

        var stored = await db.Buildings.SingleAsync();
        Assert.Empty(warnings);
        Assert.InRange(stored.CreatedAt, before, DateTime.UtcNow.AddSeconds(5));
        Assert.Equal("", stored.PaymentLabel);
        Assert.Empty(db.Floors);
        Assert.Empty(db.Apartments);
        Assert.Empty(db.FinancialCategories);
    }

    [Fact]
    public async Task SaveAsync_ClampsOverlongValuesToColumnLimits()
    {
        await using var db = new AppDbContext(CreateOptions());
        var src = new Building
        {
            Id = "b1",
            BuildingNumber = new string('b', 60),
            Name = new string('n', 250),
            DataVersion = new string('v', 25),
            LogoUrl = new string('l', 1200),
            AdminWhatsapp = new string('w', 40),
            PaymentInfo = new PaymentInfo
            {
                Label = new string('p', 250),
                AccountNumber = new string('a', 120),
                Phone = new string('q', 40),
                Notes = new string('o', 700)
            },
            Floors =
            {
                new Floor { Id = "f1", Label = new string('f', 150), DeletedBy = new string('d', 250) }
            },
            Apartments =
            {
                new Apartment
                {
                    Id = "a1",
                    FloorId = "f1",
                    Owner = new string('o', 250),
                    Phone = new string('p', 40),
                    Email = new string('e', 300),
                    Label = new string('l', 150),
                    Notes = new string('n', 1100),
                    DisabledReason = new string('r', 550),
                    DeletedBy = new string('x', 250),
                    Settings = new UserSettingsDoc
                    {
                        Language = new string('g', 16),
                        PreferredPaymentMethod = new string('m', 40),
                        NotificationPreferences = null!
                    }
                },
                new Apartment
                {
                    Id = "a2",
                    FloorId = "f1",
                    Number = 2,
                    Settings = new UserSettingsDoc { PreferredPaymentMethod = null! }
                }
            },
            ExpenseCategories =
            {
                new FinancialCategory { Id = "c1", Name = new string('c', 250), Color = new string('k', 30) }
            }
        };

        await BuildingSqlMapper.SaveAsync(db, src);

        var stored = await db.Buildings.SingleAsync();
        Assert.Equal(50, stored.BuildingNumber.Length);
        Assert.Equal(200, stored.Name.Length);
        Assert.Equal(20, stored.DataVersion.Length);
        Assert.Equal(1000, stored.LogoUrl.Length);
        Assert.Equal(32, stored.AdminWhatsapp.Length);
        Assert.Equal(200, stored.PaymentLabel.Length);
        Assert.Equal(100, stored.PaymentAccountNumber.Length);
        Assert.Equal(32, stored.PaymentPhone.Length);
        Assert.Equal(500, stored.PaymentNotes.Length);

        var floor = await db.Floors.SingleAsync();
        Assert.Equal(100, floor.Label.Length);
        Assert.Equal(200, floor.DeletedBy.Length);

        var apartment = await db.Apartments.SingleAsync(x => x.Id == "a1");
        Assert.Equal(200, apartment.Owner.Length);
        Assert.Equal(32, apartment.Phone.Length);
        Assert.Equal(256, apartment.Email.Length);
        Assert.Equal(100, apartment.Label.Length);
        Assert.Equal(1000, apartment.Notes.Length);
        Assert.Equal(500, apartment.DisabledReason.Length);
        Assert.Equal(200, apartment.DeletedBy.Length);
        Assert.Equal(10, apartment.Language.Length);
        Assert.Equal(30, apartment.PreferredPaymentMethod.Length);
        Assert.True(apartment.NotifyWhatsApp);
        Assert.False(apartment.NotifyEmail);
        Assert.True(apartment.NotifyInApp);

        var second = await db.Apartments.SingleAsync(x => x.Id == "a2");
        Assert.Equal("instapay", second.PreferredPaymentMethod);

        var category = await db.FinancialCategories.SingleAsync();
        Assert.Equal(200, category.Name.Length);
        Assert.Equal(20, category.Color.Length);
    }
}
