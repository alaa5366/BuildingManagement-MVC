using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S17 coverage for apartment-level mapping inside <see cref="BuildingSqlMapper.LoadAsync"/>:
/// configured settings are restored and default settings stay implicit.
/// </summary>
public sealed class BuildingSqlMapperApartmentLoadCoverageS17Tests
{
    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("s17-apartment-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    [Fact]
    public async Task LoadAsync_ParsesApartmentDatesAndDropsInvalidOnes()
    {
        await using var db = new AppDbContext(CreateOptions());
        db.Buildings.Add(new BuildingEntity { Id = "b1", BuildingNumber = "1" });
        db.Apartments.AddRange(
            new ApartmentEntity
            {
                BuildingId = "b1", Id = "dated", Number = 1,
                OpenDate = new DateOnly(2025, 1, 2), CloseDate = new DateOnly(2025, 6, 7)
            },
            new ApartmentEntity
            {
                BuildingId = "b1", Id = "undated", Number = 2,
                OpenDate = null, CloseDate = null
            });
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, "b1");

        Assert.NotNull(result);
        var byId = result!.Apartments.ToDictionary(x => x.Id);
        Assert.Equal("2025-01-02", byId["dated"].OpenDate);
        Assert.Equal("2025-06-07", byId["dated"].CloseDate);
        Assert.Equal("", byId["undated"].OpenDate);
        Assert.Null(byId["undated"].CloseDate);
    }

    [Fact]
    public async Task LoadAsync_MapsApartmentSettingsOnlyWhenTheyDifferFromDefaults()
    {
        var updatedAt = new DateTime(2026, 11, 19, 3, 45, 12, DateTimeKind.Utc);
        await using var db = new AppDbContext(CreateOptions());
        db.Buildings.Add(new BuildingEntity { Id = "b1", BuildingNumber = "1" });
        db.Apartments.AddRange(
            new ApartmentEntity { BuildingId = "b1", Id = "default", Number = 1 },
            new ApartmentEntity { BuildingId = "b1", Id = "language", Number = 2, Language = "en" },
            new ApartmentEntity { BuildingId = "b1", Id = "updated-at", Number = 3, SettingsUpdatedAt = updatedAt },
            new ApartmentEntity { BuildingId = "b1", Id = "updated-by", Number = 4, SettingsUpdatedBy = "admin" },
            new ApartmentEntity { BuildingId = "b1", Id = "email", Number = 5, NotifyEmail = true },
            new ApartmentEntity { BuildingId = "b1", Id = "whatsapp", Number = 6, NotifyWhatsApp = false },
            new ApartmentEntity { BuildingId = "b1", Id = "payment", Number = 7, PreferredPaymentMethod = "cash" },
            new ApartmentEntity { BuildingId = "b1", Id = "in-app", Number = 8, NotifyInApp = false });
        await db.SaveChangesAsync();

        var result = await BuildingSqlMapper.LoadAsync(db, "b1");

        Assert.NotNull(result);
        var byId = result!.Apartments.ToDictionary(x => x.Id);
        Assert.Null(byId["default"].Settings);

        var language = byId["language"].Settings;
        Assert.NotNull(language);
        Assert.Equal("en", language!.Language);
        Assert.True(language.NotificationPreferences.WhatsApp);
        Assert.False(language.NotificationPreferences.Email);
        Assert.True(language.NotificationPreferences.InApp);
        Assert.Equal("instapay", language.PreferredPaymentMethod);
        Assert.Null(language.UpdatedAt);
        Assert.Null(language.UpdatedBy);

        var updatedAtSettings = byId["updated-at"].Settings;
        Assert.NotNull(updatedAtSettings);
        Assert.Equal("2026-11-19T03:45:12.000Z", updatedAtSettings!.UpdatedAt);
        Assert.Equal("admin", byId["updated-by"].Settings!.UpdatedBy);
        Assert.True(byId["email"].Settings!.NotificationPreferences.Email);
        Assert.False(byId["whatsapp"].Settings!.NotificationPreferences.WhatsApp);
        Assert.Equal("cash", byId["payment"].Settings!.PreferredPaymentMethod);
        Assert.False(byId["in-app"].Settings!.NotificationPreferences.InApp);
    }
}
