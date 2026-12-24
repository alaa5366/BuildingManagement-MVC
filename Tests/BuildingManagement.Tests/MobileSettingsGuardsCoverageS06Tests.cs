using System.Net;
using System.Net.Http.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers additional branches of the mobile settings endpoints in
/// MobileApiRegistration.Settings1: PIN validation and service errors on the own-settings
/// update, the SuperAdmin building-settings scope, admin scope mismatches and the
/// building-list guard.
/// </summary>
public sealed class MobileSettingsGuardsCoverageS06Tests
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

    private static object OwnUpdate(string? currentPin = null, string? newPin = null,
        string? confirmNewPin = null, string? email = null) => new
    {
        displayName = "S06 Resident", language = "ar", preferredPaymentMethod = "cash",
        notificationPreferences = new { whatsApp = true, email = false, inApp = true },
        currentPin, newPin, confirmNewPin, primaryEmail = email
    };

    [Fact]
    public async Task Own_settings_update_rejects_non_numeric_pins_and_surfaces_service_errors()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var resident = Resident(host, actors);

        var nonNumeric = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(currentPin: "1234", newPin: "12345a", confirmNewPin: "12345a"));
        Assert.Equal(HttpStatusCode.BadRequest, nonNumeric.StatusCode);

        var wrongCurrentPin = await resident.PutAsJsonAsync("/api/v1/mobile/settings/own",
            OwnUpdate(currentPin: "1234", email: "new-address@example.test"));
        Assert.Equal(HttpStatusCode.BadRequest, wrongCurrentPin.StatusCode);
    }

    [Fact]
    public async Task Building_settings_use_the_superadmin_scope_when_requested()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        var superAdmin = SuperAdmin(host, actors);

        var missingId = await superAdmin.GetAsync("/api/v1/mobile/settings/building");
        Assert.Equal(HttpStatusCode.BadRequest, missingId.StatusCode);

        var read = await superAdmin.GetAsync(
            "/api/v1/mobile/settings/building?buildingId=" + actors.BuildingId);
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);

        var saved = await superAdmin.PutAsJsonAsync(
            "/api/v1/mobile/settings/building?buildingId=" + actors.BuildingId, new
            {
                displayName = "S06 Tower", address = "Street", whatsappNumber = "01000000000",
                invoiceDayOfMonth = 5, expenseDistribution = "equal", votingQuorumPercent = 50,
                currency = "EGP"
            });
        Assert.Equal(HttpStatusCode.NoContent, saved.StatusCode);
    }

    [Fact]
    public async Task Building_settings_reject_a_mismatched_admin_scope_and_other_roles()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        var mismatched = await Admin(host, actors).GetAsync(
            "/api/v1/mobile/settings/building?buildingId=another-building");
        Assert.Equal(HttpStatusCode.Forbidden, mismatched.StatusCode);

        var mismatchedWrite = await Admin(host, actors).PutAsJsonAsync(
            "/api/v1/mobile/settings/building?buildingId=another-building", new
            {
                displayName = "Tower", address = "Street", whatsappNumber = "1",
                invoiceDayOfMonth = 5, expenseDistribution = "equal", votingQuorumPercent = 50,
                currency = "EGP"
            });
        Assert.Equal(HttpStatusCode.Forbidden, mismatchedWrite.StatusCode);

        var residentWrite = await Resident(host, actors).PutAsJsonAsync(
            "/api/v1/mobile/settings/building", new
            {
                displayName = "Tower", address = "Street", whatsappNumber = "1",
                invoiceDayOfMonth = 5, expenseDistribution = "equal", votingQuorumPercent = 50,
                currency = "EGP"
            });
        Assert.Equal(HttpStatusCode.Forbidden, residentWrite.StatusCode);
    }

    [Fact]
    public async Task Building_settings_forbid_a_superadmin_without_the_permission()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;
        await using (var db = host.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(db.RolePermissions.Where(item =>
                item.RoleKey == "superadmin" && item.PermissionKey == "settings.manage.building"));
            await db.SaveChangesAsync();
        }
        var superAdmin = SuperAdmin(host, actors);

        Assert.Equal(HttpStatusCode.Forbidden,
            (await superAdmin.GetAsync("/api/v1/mobile/settings/building?buildingId=" + actors.BuildingId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden,
            (await superAdmin.PutAsJsonAsync("/api/v1/mobile/settings/building?buildingId=" + actors.BuildingId,
                new
                {
                    displayName = "Tower", address = "Street", whatsappNumber = "1",
                    invoiceDayOfMonth = 5, expenseDistribution = "equal", votingQuorumPercent = 50,
                    currency = "EGP"
                })).StatusCode);
    }

    [Fact]
    public async Task Buildings_list_forbids_a_building_admin()
    {
        var (host, actors) = await StartAsync();
        await using var _ = host;

        var response = await Admin(host, actors).GetAsync("/api/v1/mobile/settings/buildings");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
