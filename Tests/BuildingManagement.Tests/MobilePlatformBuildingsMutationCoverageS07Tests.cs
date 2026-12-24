using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Models;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile superadmin building mutation endpoints (S07, segment 15):
/// building update validation/conflicts and building deletion, plus their guards.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobilePlatformBuildingsMutationCoverageS07Tests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Update_building_validates_conflicts_and_persists()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = new Building { Id = "b1", Name = "Old", BuildingNumber = "BLD-001" };
        host.BuildingStore.Summaries.Add(new Building { Id = "b2", Name = "Other", BuildingNumber = "BLD-002" });
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1",
            new { name = " ", buildingNumber = (string?)null, adminWhatsapp = (string?)null, logoUrl = (string?)null });
        var conflict = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1",
            new { name = "New name", buildingNumber = "BLD-002", adminWhatsapp = "+20100000000", logoUrl = "logo" });
        var ok = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1",
            new { name = " New name ", buildingNumber = "BLD-001", adminWhatsapp = "+20100000000", logoUrl = "logo" });
        host.BuildingStore.BuildingToReturn = null;
        var missing = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/none",
            new { name = "New name", buildingNumber = (string?)null, adminWhatsapp = (string?)null, logoUrl = (string?)null });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, conflict.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.Equal("New name", Assert.Single(host.BuildingStore.SavedBuildings).Name);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        Assert.Equal("building-not-found", (await ReadJsonAsync(missing)).GetProperty("error").GetString());
        host.Audit.Verify(item => item.LogAsync("building.updated", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(),
            It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Building_mutations_forbid_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignIn("admin");

        var update = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1",
            new { name = "New name", buildingNumber = (string?)null, adminWhatsapp = (string?)null, logoUrl = (string?)null });
        var delete = await host.Client.DeleteAsync("/api/v1/mobile/superadmin/buildings/b1");

        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
    }
}
