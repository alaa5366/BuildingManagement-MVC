using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers <see cref="TargetWhatsAppService.GenerateAsync"/>: template resolution (built-in and
/// saved), the global WhatsApp switch, building/apartment/floor lookups, placeholder rendering,
/// payment details, phone validation and the generated wa.me link.
/// </summary>
public sealed class TargetWhatsAppServiceGenerateCoverageS22
{
    private const string BuildingId = "building-1";
    private const string ApartmentId = "apt-1";

    [Fact]
    public async Task GenerateAsync_UnknownBuiltInTemplate_ThrowsArgumentException()
    {
        var service = CreateService(CreateOptions());

        var ex = await Assert.ThrowsAsync<ArgumentException>(
            () => service.GenerateAsync(BuildingId, ApartmentId, "missing-template", Extra(), "https://example.com"));

        Assert.Equal("templateId", ex.ParamName);
    }

    [Fact]
    public async Task GenerateAsync_MalformedSavedTemplateId_ThrowsArgumentException()
    {
        var service = CreateService(CreateOptions());

        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GenerateAsync(BuildingId, ApartmentId, "saved:not-a-guid", Extra(), "https://example.com"));
    }

    [Fact]
    public async Task GenerateAsync_MissingOrInactiveSavedTemplate_ThrowsArgumentException()
    {
        var options = CreateOptions();
        var inactiveId = Guid.NewGuid();
        await using (var db = new AppDbContext(options))
        {
            db.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = inactiveId,
                BuildingId = BuildingId,
                Name = "Inactive",
                Message = "inactive",
                IsActive = false
            });
            await db.SaveChangesAsync();
        }

        var service = CreateService(options);
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GenerateAsync(BuildingId, ApartmentId, $"saved:{Guid.NewGuid()}", Extra(), "https://example.com"));
        await Assert.ThrowsAsync<ArgumentException>(
            () => service.GenerateAsync(BuildingId, ApartmentId, $"saved:{inactiveId}", Extra(), "https://example.com"));
    }

    [Fact]
    public async Task GenerateAsync_WhatsAppDisabled_ThrowsInvalidOperationException()
    {
        var options = CreateOptions();
        await SeedAsync(options, enableWhatsApp: false);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(options).GenerateAsync(BuildingId, ApartmentId, "general", Extra(), "https://example.com"));

        Assert.Contains("معطلة", ex.Message);
    }

    [Fact]
    public async Task GenerateAsync_WithoutAGlobalSettingsRow_StillGenerates()
    {
        var options = CreateOptions();
        await SeedAsync(options, includeSettings: false);

        var result = await CreateService(options)
            .GenerateAsync(BuildingId, ApartmentId, "general", Extra(), "https://example.com");

        Assert.NotNull(result);
    }

    [Fact]
    public async Task GenerateAsync_MissingBuilding_ReturnsNull()
    {
        var result = await CreateService(CreateOptions())
            .GenerateAsync(BuildingId, ApartmentId, "general", Extra(), "https://example.com");

        Assert.Null(result);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task GenerateAsync_ClosedOrDisabledApartment_ReturnsNull(bool closed, bool disabled)
    {
        var options = CreateOptions();
        await SeedAsync(options);
        await using (var db = new AppDbContext(options))
        {
            var apartment = await db.Apartments.SingleAsync();
            apartment.IsClosed = closed;
            apartment.IsDisabled = disabled;
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options)
            .GenerateAsync(BuildingId, ApartmentId, "general", Extra(), "https://example.com");

        Assert.Null(result);
    }

    [Fact]
    public async Task GenerateAsync_MissingApartment_ReturnsNull()
    {
        var options = CreateOptions();
        await SeedAsync(options);

        var result = await CreateService(options)
            .GenerateAsync(BuildingId, "missing-apt", "general", Extra(), "https://example.com");

        Assert.Null(result);
    }

    [Fact]
    public async Task GenerateAsync_InvalidApartmentPhone_ThrowsInvalidOperationException()
    {
        var options = CreateOptions();
        await SeedAsync(options, phone: "123");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => CreateService(options).GenerateAsync(BuildingId, ApartmentId, "reminder", Extra(), "https://example.com"));

        Assert.Contains("رقم هاتف الشقة", ex.Message);
    }

    [Fact]
    public async Task GenerateAsync_RendersBuiltInTemplateWithBuildingApartmentAndPaymentData()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var extra = new Dictionary<string, string>
        {
            ["amount"] = "500",
            ["note"] = "note",
            ["share"] = "share",
            ["message"] = "message",
            ["unknown"] = "ignored"
        };

        var result = Assert.IsType<WhatsAppResultViewModel>(await CreateService(options)
            .GenerateAsync(BuildingId, ApartmentId, "reminder", extra, "https://example.com/app/"));

        Assert.Equal("🔔 تذكير بالدفع", result.TemplateName);
        Assert.Equal(7, result.ApartmentNumber);
        Assert.Contains("Owner One", result.Message);
        Assert.Contains("Tower", result.Message);
        Assert.Contains("الشقة: 7", result.Message);
        Assert.Contains("الطريقة: Instapay", result.Message);
        Assert.Contains("رقم الحساب: 123456", result.Message);
        Assert.Contains("رقم الهاتف: 01000000000", result.Message);
        Assert.Contains("Pay before the 5th", result.Message);
        Assert.Contains("المبلغ المطلوب: 500", result.Message);
        Assert.DoesNotContain("{", result.Message);
        Assert.StartsWith("https://wa.me/01001234567?text=", result.Link);
    }

    [Fact]
    public async Task GenerateAsync_WelcomeTemplateUsesOwnerFallbackAndDashForAMissingFloor()
    {
        var options = CreateOptions();
        await SeedAsync(options, owner: "", floorId: "missing-floor");

        var result = await CreateService(options)
            .GenerateAsync(BuildingId, ApartmentId, "welcome", Extra(), "https://example.com");

        Assert.NotNull(result);
        Assert.Contains("ساكن شقة 7", result.Message);
        Assert.Contains("الدور: —", result.Message);
        Assert.Contains("https://example.com/Account/UnifiedLogin", result.Message);
    }

    [Fact]
    public async Task GenerateAsync_SavedTemplateRendersItsMessage()
    {
        var options = CreateOptions();
        await SeedAsync(options);
        var templateId = Guid.NewGuid();
        await using (var db = new AppDbContext(options))
        {
            db.SavedWhatsAppTemplates.Add(new SavedWhatsAppTemplateEntity
            {
                Id = templateId,
                BuildingId = BuildingId,
                Name = "Custom",
                Message = "Hi {owner} at {building} - {apt}",
                IsActive = true
            });
            await db.SaveChangesAsync();
        }

        var result = await CreateService(options)
            .GenerateAsync(BuildingId, ApartmentId, $"saved:{templateId}", Extra(), "https://example.com");

        Assert.NotNull(result);
        Assert.Equal("Custom", result.TemplateName);
        Assert.Equal("Hi Owner One at Tower - 7", result.Message);
    }

    private static Dictionary<string, string> Extra() => new();

    private static async Task SeedAsync(
        DbContextOptions<AppDbContext> options,
        bool enableWhatsApp = true,
        bool includeSettings = true,
        string phone = "01001234567",
        string owner = "Owner One",
        string floorId = "floor-1")
    {
        await using var db = new AppDbContext(options);
        db.Buildings.Add(new BuildingEntity
        {
            Id = BuildingId,
            BuildingNumber = "BLD-1",
            Name = "Tower",
            PaymentLabel = "Instapay",
            PaymentAccountNumber = "123456",
            PaymentPhone = "01000000000",
            PaymentNotes = "Pay before the 5th"
        });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "floor-1", Label = "Ground" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId,
            Id = ApartmentId,
            FloorId = floorId,
            Number = 7,
            Owner = owner,
            Phone = phone
        });
        if (includeSettings)
            db.GlobalApplicationSettings.Add(new GlobalApplicationSettingsEntity
            {
                SettingsId = "global",
                EnableWhatsApp = enableWhatsApp
            });
        await db.SaveChangesAsync();
    }

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .Options;

    private static TargetWhatsAppService CreateService(DbContextOptions<AppDbContext> options) =>
        new(new TestDbContextFactory(options));

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }
}
