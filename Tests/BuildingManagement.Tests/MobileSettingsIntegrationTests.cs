using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile settings endpoints: an own-settings round trip with
/// unchanged values, and the validation/authorization guards that must reject before
/// anything is written.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileSettingsIntegrationTests
{
    private const string DeviceId = "integration-device-settings";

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
    public async Task Resident_can_round_trip_own_settings_unchanged()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var current = await client.GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/own");
        var preferences = current.GetProperty("notificationPreferences");

        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/own", new
        {
            displayName = current.GetProperty("displayName").GetString(),
            legalName = current.GetProperty("legalName").GetString(),
            primaryEmail = current.GetProperty("primaryEmail").GetString(),
            primaryPhone = current.GetProperty("primaryPhone").GetString(),
            whatsapp = current.GetProperty("whatsapp").GetString(),
            photoUrl = current.GetProperty("photoUrl").GetString(),
            apartmentLabel = current.GetProperty("apartmentLabel").GetString(),
            language = current.GetProperty("language").GetString(),
            preferredPaymentMethod = current.GetProperty("preferredPaymentMethod").GetString(),
            notificationPreferences = new
            {
                whatsApp = preferences.GetProperty("whatsApp").GetBoolean(),
                email = preferences.GetProperty("email").GetBoolean(),
                inApp = preferences.GetProperty("inApp").GetBoolean()
            },
            currentPin = (string?)null,
            newPin = (string?)null,
            confirmNewPin = (string?)null
        });

        var body = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.NoContent, body);
    }

    [SqlServerFact]
    public async Task Own_settings_update_rejects_a_short_display_name()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/own", new
        {
            displayName = "x",
            language = "ar",
            preferredPaymentMethod = "cash",
            notificationPreferences = new { whatsApp = true, email = false, inApp = true }
        });

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
    }

    [SqlServerFact]
    public async Task Own_settings_update_rejects_an_incomplete_pin_change()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/own", new
        {
            displayName = "Resident",
            language = "ar",
            preferredPaymentMethod = "cash",
            notificationPreferences = new { whatsApp = true, email = false, inApp = true },
            newPin = "123",
            confirmNewPin = "123"
        });

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_can_round_trip_the_building_settings()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var current = await client.GetFromJsonAsync<JsonElement>("/api/v1/mobile/settings/building");
        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = current.GetProperty("displayName").GetString(),
            address = current.GetProperty("address").GetString(),
            whatsappNumber = current.GetProperty("whatsappNumber").GetString(),
            invoiceDayOfMonth = current.GetProperty("invoiceDayOfMonth").GetInt32(),
            expenseDistribution = current.GetProperty("expenseDistribution").GetString(),
            votingQuorumPercent = current.GetProperty("votingQuorumPercent").GetInt32(),
            currency = current.GetProperty("currency").GetString()
        });

        var body = await update.Content.ReadAsStringAsync();
        Assert.True(update.StatusCode == HttpStatusCode.NoContent, body);
    }

    [SqlServerFact]
    public async Task Building_settings_update_with_invalid_values_returns_a_validation_problem()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = "Tower",
            address = "Address",
            whatsappNumber = "01000000000",
            invoiceDayOfMonth = 99,
            expenseDistribution = "equal",
            votingQuorumPercent = 50,
            currency = "EGP"
        });

        Assert.Equal(HttpStatusCode.BadRequest, update.StatusCode);
    }

    [SqlServerFact]
    public async Task Building_settings_update_as_resident_is_forbidden()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var update = await client.PutAsJsonAsync("/api/v1/mobile/settings/building", new
        {
            displayName = "Tower",
            address = "Address",
            whatsappNumber = "01000000000",
            invoiceDayOfMonth = 5,
            expenseDistribution = "equal",
            votingQuorumPercent = 50,
            currency = "EGP"
        });

        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
    }
}
