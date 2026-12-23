using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mutating building-management endpoints of the mobile API:
/// the admin floor lifecycle plus the validation guards of the apartment endpoints.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileBuildingManagementIntegrationTests
{
    private const string DeviceId = "integration-device-building-management";

    private static async Task<(HttpClient Client, string AccessToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (client, accessToken!);
    }

    [SqlServerFact]
    public async Task Admin_can_create_restore_and_delete_a_floor()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var label = "IT Floor " + Guid.NewGuid().ToString("N")[..8];
        var created = await client.PostAsJsonAsync("/api/v1/mobile/building-management/floors", new { label });
        var createdBody = await created.Content.ReadAsStringAsync();
        Assert.True(created.StatusCode == HttpStatusCode.OK, createdBody);
        using var createdDocument = JsonDocument.Parse(createdBody);
        var floorId = createdDocument.RootElement.GetProperty("floorId").GetString();
        Assert.False(string.IsNullOrWhiteSpace(floorId));

        var deleted = await client.DeleteAsync($"/api/v1/mobile/building-management/floors/{floorId}");
        Assert.Equal(HttpStatusCode.OK, deleted.StatusCode);

        var restored = await client.PostAsync($"/api/v1/mobile/building-management/floors/{floorId}/restore", null);
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);

        // Leave no active fixture behind.
        var deletedAgain = await client.DeleteAsync($"/api/v1/mobile/building-management/floors/{floorId}");
        Assert.Equal(HttpStatusCode.OK, deletedAgain.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_building_management_read_returns_the_building_structure()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.GetAsync("/api/v1/mobile/building-management");
        var body = await response.Content.ReadAsStringAsync();

        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("buildingId").GetString()));
        Assert.True(document.RootElement.GetProperty("apartments").GetArrayLength() > 0);
    }

    [SqlServerFact]
    public async Task Admin_apartment_status_with_an_unknown_action_returns_bad_request()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var apartmentId = await FirstApartmentIdAsync(client);

        var response = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/building-management/apartments/{apartmentId}/status",
            new { action = "bogus", reason = "test" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_apartment_update_with_an_empty_owner_returns_bad_request()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var apartmentId = await FirstApartmentIdAsync(client);

        var response = await client.PutAsJsonAsync(
            $"/api/v1/mobile/building-management/apartments/{apartmentId}",
            new { owner = "", label = "", monthlyFee = 0, notes = "", email = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Resident_cannot_read_or_change_the_building_structure()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var read = await client.GetAsync("/api/v1/mobile/building-management");
        var createFloor = await client.PostAsJsonAsync(
            "/api/v1/mobile/building-management/floors", new { label = "Resident Floor" });

        Assert.Equal(HttpStatusCode.Forbidden, read.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, createFloor.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_resident_endpoints_for_an_unknown_id_return_not_found()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var unknown = Guid.NewGuid().ToString("D");

        var update = await client.PutAsJsonAsync($"/api/v1/mobile/admin/residents/{unknown}", new
        {
            name = "Resident", phone = "01000000001", whatsapp = "01000000001",
            email = (string?)null, isPrimary = false, isOwner = false
        });
        var move = await client.PostAsJsonAsync(
            $"/api/v1/mobile/admin/residents/{unknown}/move", new { targetApartmentId = "a1" });
        var status = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/admin/residents/{unknown}/status", new { action = "disable", reason = "test" });

        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, move.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, status.StatusCode);
    }

    [SqlServerFact]
    public async Task Creating_a_resident_with_invalid_data_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var response = await client.PostAsJsonAsync("/api/v1/mobile/admin/residents", new
        {
            apartmentId = "a1", name = "", phone = "01000000001",
            whatsapp = (string?)null, email = (string?)null, isPrimary = false, isOwner = false
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Updating_a_resident_with_an_invalid_name_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var residentId = await FirstResidentIdAsync(client);

        var response = await client.PutAsJsonAsync($"/api/v1/mobile/admin/residents/{residentId}", new
        {
            name = "", phone = "01000000001", whatsapp = "01000000001",
            email = (string?)null, isPrimary = false, isOwner = false
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Resident_status_with_an_invalid_action_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var residentId = await FirstResidentIdAsync(client);

        var response = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/admin/residents/{residentId}/status", new { action = "bogus", reason = "test" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_apartment_update_with_the_current_values_round_trips()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var (apartmentId, owner, label, monthlyFee, notes, email) = await FirstApartmentAsync(client);

        var response = await client.PutAsJsonAsync(
            $"/api/v1/mobile/building-management/apartments/{apartmentId}",
            new { owner, label, monthlyFee, notes, email });

        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
    }

    [SqlServerFact]
    public async Task Admin_apartment_status_with_the_current_state_returns_conflict()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");
        var (apartmentId, isClosed) = await FirstApartmentStateAsync(client);

        // The action that matches the current state must be a conflict, never a write.
        var response = await client.PatchAsJsonAsync(
            $"/api/v1/mobile/building-management/apartments/{apartmentId}/status",
            new { action = isClosed ? "close" : "open", reason = "test" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    private static async Task<(string Id, bool IsClosed)> FirstApartmentStateAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/mobile/building-management");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var apartment = document.RootElement.GetProperty("apartments")[0];
        return (apartment.GetProperty("id").GetString()!, apartment.GetProperty("isClosed").GetBoolean());
    }

    private static async Task<(string Id, string Owner, string Label, decimal MonthlyFee, string Notes, string Email)>
        FirstApartmentAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/mobile/building-management");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var apartment = document.RootElement.GetProperty("apartments")[0];
        return (apartment.GetProperty("id").GetString()!,
            apartment.GetProperty("owner").GetString() ?? "",
            apartment.GetProperty("label").GetString() ?? "",
            apartment.GetProperty("monthlyFee").GetDecimal(),
            apartment.GetProperty("notes").GetString() ?? "",
            apartment.GetProperty("email").GetString() ?? "");
    }

    private static async Task<string> FirstApartmentIdAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/mobile/building-management");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        return document.RootElement.GetProperty("apartments")[0].GetProperty("id").GetString()!;
    }

    private static async Task<string> FirstResidentIdAsync(HttpClient client)
    {
        var response = await client.GetAsync("/api/v1/mobile/admin/residents");
        var body = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, body);
        using var document = JsonDocument.Parse(body);
        var residents = document.RootElement.GetProperty("residents");
        Assert.True(residents.GetArrayLength() > 0);
        return residents[0].GetProperty("id").GetString()!;
    }
}
