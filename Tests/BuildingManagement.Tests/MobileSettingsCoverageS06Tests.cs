using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the non-MFA mobile settings endpoints registered by
/// MobileApiRegistration.Settings1: own settings read/update, building settings for admins,
/// global settings for SuperAdmins and the building option list, including their
/// validation and authorization guards.
/// </summary>
public sealed class MobileSettingsCoverageS06Tests
{
    private static async Task<(MobileCoverageS06Host Host, MobileCoverageS06Actors Actors)> StartAsync()
    {
        var host = await MobileCoverageS06Host.StartAsync();
        MobileCoverageS06Actors actors;
        await using (var db = host.CreateDbContext())
            actors = await MobileCoverageS06Seed.SeedAsync(db);
        return (host, actors);
    }

    private static HttpClient Resident(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.ResidentId.ToString("D"), "resident", actors.BuildingId,
            actors.ApartmentId, actors.TenantId, MobileCoverageS06Actors.Stamp);

    private static HttpClient Admin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.AdminId.ToString("D"), "admin", actors.BuildingId,
            tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp);

    private static HttpClient SuperAdmin(MobileCoverageS06Host host, MobileCoverageS06Actors actors) =>
        host.CreateClient(actors.SuperAdminId.ToString("D"), "superadmin",
            stamp: MobileCoverageS06Actors.Stamp, email: MobileCoverageS06Host.SuperAdminEmail,
            freshMfa: true);

    private static object OwnUpdate(string displayName = "S06 Resident", string? email = null,
        string? phone = null, string? whatsapp = null, string language = "ar",
        string payment = "cash", string? currentPin = null, string? newPin = null,
        string? confirmNewPin = null) => new
    {
        displayName, legalName = "S06 Resident Legal", primaryEmail = email, primaryPhone = phone,
        whatsapp, photoUrl = (string?)null, apartmentLabel = "A-101", language,
        preferredPaymentMethod = payment,
        notificationPreferences = new { whatsApp = true, email = false, inApp = true },
        currentPin, newPin, confirmNewPin
    };

    [Fact]
    public async Task Own_settings_requires_an_authenticated_valid_context()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Unauthorized,
            (await host.Client.GetAsync("/api/v1/mobile/settings/own")).StatusCode);
        var missingStamp = host.CreateClient(actors.ResidentId.ToString("D"), "resident", stamp: null);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await missingStamp.GetAsync("/api/v1/mobile/settings/own")).StatusCode);
    }

    [Fact]
    public async Task Resident_reads_and_round_trips_own_settings()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var resident = Resident(host, actors);

        var current = await resident.GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/own");
        Assert.Equal("S06 Resident", current.GetProperty("displayName").GetString());

        var update = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(phone: current.GetProperty("primaryPhone").GetString()));
        Assert.Equal(HttpStatusCode.NoContent, update.StatusCode);

        await using var db = host.CreateDbContext();
        var apartment = await Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions
            .SingleAsync(db.Apartments, item => item.Id == MobileCoverageS06Actors.Apartment);
        Assert.Equal("cash", apartment.PreferredPaymentMethod);
    }

    [Fact]
    public async Task Own_settings_update_rejects_invalid_payloads()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var resident = Resident(host, actors);

        var shortName = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own", OwnUpdate("x"));
        Assert.Equal(HttpStatusCode.BadRequest, shortName.StatusCode);

        var badPin = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(newPin: "123", confirmNewPin: "123"));
        Assert.Equal(HttpStatusCode.BadRequest, badPin.StatusCode);

        var contactWithoutPin = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(email: "changed@example.test"));
        Assert.Equal(HttpStatusCode.BadRequest, contactWithoutPin.StatusCode);

        var badLanguage = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(language: "xx"));
        Assert.Equal(HttpStatusCode.BadRequest, badLanguage.StatusCode);
    }

    [Fact]
    public async Task Building_settings_round_trip_for_admin_and_reject_invalid_values()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var admin = Admin(host, actors);

        var current = await admin.GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/building");
        Assert.Equal("S06 Tower", current.GetProperty("displayName").GetString());

        var saved = await admin.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = "S06 Tower Updated", address = "S06 Street", whatsappNumber = "01000000000",
            invoiceDayOfMonth = 7, expenseDistribution = "by_area", votingQuorumPercent = 60,
            currency = "USD"
        });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var invalid = await admin.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = "Tower", address = "Street", whatsappNumber = "01000000000",
            invoiceDayOfMonth = 99, expenseDistribution = "equal", votingQuorumPercent = 50,
            currency = "EGP"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Building_settings_forbids_residents_and_admins_without_a_building_scope()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Resident(host, actors).GetAsync("/api/v1/mobile/settings/building")).StatusCode);
        var unscopedAdmin = host.CreateClient(actors.AdminId.ToString("D"), "admin",
            stamp: MobileCoverageS06Actors.Stamp);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await unscopedAdmin.GetAsync("/api/v1/mobile/settings/building")).StatusCode);
        var deniedAdmin = host.CreateClient(Guid.NewGuid().ToString("D"), "admin",
            actors.BuildingId, tenantId: actors.TenantId, stamp: MobileCoverageS06Actors.Stamp);
        Assert.Equal(HttpStatusCode.Unauthorized,
            (await deniedAdmin.GetAsync("/api/v1/mobile/settings/building")).StatusCode);
    }

    [Fact]
    public async Task Global_settings_read_and_write_for_superadmin()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var superAdmin = SuperAdmin(host, actors);

        var current = await superAdmin.GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/global");
        Assert.Equal("ar", current.GetProperty("defaultLanguage").GetString());

        var saved = await superAdmin.PutAsJsonAsync("/api/v1/mobile/settings/global", new
        {
            appName = "S06 Platform", defaultLanguage = "en", enablePolls = true,
            enableMaintenance = false, enableOcr = false, enableQrAccess = true,
            enableWhatsApp = false, sessionTimeoutDays = 5, maxPinAttempts = 4,
            whatsappApiToken = "token", whatsappPhoneId = "phone"
        });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);

        var invalid = await superAdmin.PutAsJsonAsync("/api/v1/mobile/settings/global", new
        {
            appName = " ", defaultLanguage = "zz", sessionTimeoutDays = 0, maxPinAttempts = 0
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
    }

    [Fact]
    public async Task Global_settings_forbids_a_building_admin()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        Assert.Equal(HttpStatusCode.Forbidden,
            (await Admin(host, actors).GetAsync("/api/v1/mobile/settings/global")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await Admin(host, actors).PutAsJsonAsync("/api/v1/mobile/settings/global",
                new { appName = "x", defaultLanguage = "ar", sessionTimeoutDays = 1, maxPinAttempts = 1 }))
            .StatusCode);
    }

    [Fact]
    public async Task Buildings_list_returns_the_seeded_building()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        var response = await SuperAdmin(host, actors).GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/buildings");

        var item = Assert.Single(response.EnumerateArray().ToArray());
        Assert.Equal(MobileCoverageS06Actors.Building, item.GetProperty("id").GetString());
        Assert.Equal("S06 Tower", item.GetProperty("name").GetString());
    }
}
