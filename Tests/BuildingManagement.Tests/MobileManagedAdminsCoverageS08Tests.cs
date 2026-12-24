using System.Net;
using System.Net.Http.Json;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the managed-administrator endpoints in
/// MobileApiRegistration.Accounts1: listing, creation, update, status, PIN change and
/// deletion, plus their validation and not-found branches.
/// </summary>
[Collection(MobileApiCoverageS08Collection.Name)]
public sealed class MobileManagedAdminsCoverageS08Tests
{
    private const string AdminsPath = "/api/v1/mobile/superadmin/admins";

    [Fact]
    public async Task Non_superadmin_impersonated_and_anonymous_actor_tokens_are_forbidden()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var buildingId = await factory.SeedBuildingAsync();

        var nonSuperAdmin = factory.CreateClient(factory.CreateToken(Guid.NewGuid(), "admin"));
        var impersonated = factory.CreateClient(factory.CreateSuperAdminToken(seed, impersonated: true));
        var withoutActor = factory.CreateClient(factory.CreateSuperAdminToken(seed, includeAccountId: false));

        var list = await nonSuperAdmin.GetAsync(AdminsPath);
        var delete = await impersonated.DeleteAsync($"{AdminsPath}/{Guid.NewGuid():D}");
        var create = await withoutActor.PostAsJsonAsync(AdminsPath, new
        {
            name = "No Actor",
            phone = "01000000077",
            buildingId,
            pin = "123456",
            permissions = Array.Empty<string>()
        });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
    }

    [Fact]
    public async Task Admin_lifecycle_list_create_update_status_pin_and_delete()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var buildingId = await factory.SeedBuildingAsync();
        await factory.SeedAdminAsync(buildingId);
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var list = await client.GetAsync($"{AdminsPath}?buildingId={buildingId}");
        var create = await client.PostAsJsonAsync(AdminsPath, new
        {
            name = "New Managed Admin",
            phone = "01000000066",
            buildingId,
            pin = "123456",
            permissions = new[] { AdminPermissions.ManageResidents }
        });
        var created = await create.Content.ReadFromJsonAsync<MobileManagedAdminMutationResponse>();
        Assert.NotNull(created);
        var adminId = created.AccountId!;

        var update = await client.PutAsJsonAsync($"{AdminsPath}/{adminId}", new
        {
            name = "Renamed Admin",
            phone = "01000000066",
            permissions = new[] { AdminPermissions.ManageResidents, AdminPermissions.ManagePolls },
            isActive = true
        });
        var deactivate = await client.PatchAsJsonAsync($"{AdminsPath}/{adminId}/status", new { activate = false });
        var changePin = await client.PostAsJsonAsync($"{AdminsPath}/{adminId}/change-pin", new { newPin = "654321" });
        var delete = await client.DeleteAsync($"{AdminsPath}/{adminId}");

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        var admins = await list.Content.ReadFromJsonAsync<MobileManagedAdminsResponse>();
        Assert.NotNull(admins);
        Assert.Equal(admins.Items.Count, admins.Total);
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);
        Assert.True(created.Success);
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        Assert.Equal(HttpStatusCode.OK, changePin.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, delete.StatusCode);
    }

    [Fact]
    public async Task Admin_mutations_report_validation_failures()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var buildingId = await factory.SeedBuildingAsync();
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var badPin = await client.PostAsJsonAsync(AdminsPath, new
        {
            name = "Bad Pin", phone = "01000000055", buildingId, pin = "12", permissions = Array.Empty<string>()
        });
        var unknownPermission = await client.PutAsJsonAsync($"{AdminsPath}/{Guid.NewGuid():D}", new
        {
            name = "Valid Name", phone = "01000000055", permissions = new[] { "not.a.permission" }, isActive = true
        });
        var badPinChange = await client.PostAsJsonAsync($"{AdminsPath}/{Guid.NewGuid():D}/change-pin",
            new { newPin = "abc" });
        var longBuildingId = await client.PostAsJsonAsync(AdminsPath, new
        {
            name = "Valid Name", phone = "01000000022", buildingId = new string('b', 65),
            pin = "123456", permissions = Array.Empty<string>()
        });
        var unusablePhone = await client.PutAsJsonAsync($"{AdminsPath}/{Guid.NewGuid():D}", new
        {
            name = "Valid Name", phone = "abc", permissions = Array.Empty<string>(), isActive = true
        });

        Assert.Equal(HttpStatusCode.BadRequest, badPin.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unknownPermission.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, badPinChange.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, longBuildingId.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, unusablePhone.StatusCode);
    }

    [Fact]
    public async Task Admin_mutations_report_missing_administrators()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));
        var missing = Guid.NewGuid();

        var update = await client.PutAsJsonAsync($"{AdminsPath}/{missing:D}", new
        {
            name = "Missing Admin", phone = "01000000044", permissions = Array.Empty<string>(), isActive = true
        });
        var status = await client.PatchAsJsonAsync($"{AdminsPath}/{missing:D}/status", new { activate = false });
        var changePin = await client.PostAsJsonAsync($"{AdminsPath}/{missing:D}/change-pin", new { newPin = "123456" });
        var delete = await client.DeleteAsync($"{AdminsPath}/{missing:D}");

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, changePin.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, delete.StatusCode);
    }

    [Fact]
    public async Task Linking_a_resident_that_does_not_exist_is_a_conflict()
    {
        await using var factory = new MobileApiCoverageS08Factory();
        var seed = await factory.SeedSuperAdminAsync();
        var buildingId = await factory.SeedBuildingAsync();
        var client = factory.CreateClient(factory.CreateSuperAdminToken(seed));

        var response = await client.PostAsJsonAsync(AdminsPath, new
        {
            name = "Linked Admin",
            phone = "01000000033",
            buildingId,
            pin = (string?)null,
            permissions = Array.Empty<string>(),
            linkExistingResident = true
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
