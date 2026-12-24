using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile superadmin apartment endpoints (S07, segment 8): apartment creation
/// validation, race and concurrency failures, apartment updates, and the shared
/// SuperAdmin guard across the building endpoints.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobilePlatformBuildingsUnitsCoverageS07Tests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [Fact]
    public async Task Create_apartment_validates_floor_and_maps_failures()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        var building = new Building { Id = "b1", Floors = [new Floor { Id = "f1", Label = "One" }] };
        host.BuildingStore.BuildingToReturn = building;
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "" });
        var unknownFloor = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f9" });
        var ok = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f1" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, unknownFloor.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var payload = await ReadJsonAsync(ok);
        Assert.Equal(1, payload.GetProperty("number").GetInt32());
        Assert.Equal("f1", payload.GetProperty("floorId").GetString());
        host.Audit.Verify(item => item.LogAsync("apartment.created", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(),
            It.IsAny<string>()), Times.Once);

        host.BuildingStore.BuildingSequence.Enqueue(new Building { Id = "b1", Floors = [new Floor { Id = "f1", Label = "One" }] });
        host.BuildingStore.BuildingSequence.Enqueue(new Building { Id = "b1" });
        var race = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f1" });
        Assert.Equal(HttpStatusCode.NotFound, race.StatusCode);
    }

    [Fact]
    public async Task Create_apartment_reports_server_error_when_apartment_cannot_be_reloaded()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingSequence.Enqueue(new Building { Id = "b1", Floors = [new Floor { Id = "f1" }] });
        host.BuildingStore.BuildingSequence.Enqueue(new Building { Id = "b1", Floors = [new Floor { Id = "f1" }] });
        host.BuildingStore.BuildingSequence.Enqueue(new Building { Id = "b1" });
        host.SignInAsSuperAdmin();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f1" });

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
    }

    [Fact]
    public async Task Create_apartment_maps_concurrency_conflict()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = new Building { Id = "b1", Floors = [new Floor { Id = "f1" }] };
        host.BuildingStore.SaveException = new DbUpdateConcurrencyException("stale");
        host.SignInAsSuperAdmin();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f1" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Update_apartment_validates_maps_and_persists()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = new Building
        {
            Id = "b1",
            Apartments = [new Apartment { Id = "a1", FloorId = "f1", Number = 4, Phone = "0100" }]
        };
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments/a1",
            new { owner = "", label = "", monthlyFee = 0m, notes = "", email = "" });
        var missingApartment = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments/a9",
            new { owner = "Owner", label = "", monthlyFee = 0m, notes = "", email = "" });
        var ok = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments/a1",
            new { owner = " New Owner ", label = " L1 ", monthlyFee = 75m, notes = "notes", email = "a@example.com" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, missingApartment.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var apartment = Assert.Single(host.BuildingStore.SavedBuildings).Apartments.Single();
        Assert.Equal("New Owner", apartment.Owner);
        Assert.Equal("L1", apartment.Label);
        Assert.Equal(75m, apartment.MonthlyFee);
        Assert.Equal("a@example.com", apartment.Email);
        host.Audit.Verify(item => item.LogAsync("apartment.updated", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(),
            It.IsAny<string>()), Times.Once);

        host.BuildingStore.SaveException = new DbUpdateConcurrencyException("stale");
        var conflict = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments/a1",
            new { owner = "Owner", label = "", monthlyFee = 0m, notes = "", email = "" });
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);
    }

    [Fact]
    public async Task Building_endpoints_forbid_non_superadmin()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignIn("admin");

        var list = await host.Client.GetAsync("/api/v1/mobile/superadmin/buildings?page=1&pageSize=10");
        var detail = await host.Client.GetAsync("/api/v1/mobile/superadmin/buildings/b1");
        var create = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings", new
        {
            name = "Tower", buildingNumber = (string?)null, adminWhatsapp = "0100000000",
            logoUrl = (string?)null, addDefaultExpenseCategories = false, addDefaultRevenueCategories = false
        });
        var floor = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/floors", new { label = "One" });
        var apartment = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments", new { floorId = "f1" });
        var update = await host.Client.PutAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/apartments/a1",
            new { owner = "Owner", label = "", monthlyFee = 0m, notes = "", email = "" });

        Assert.All(new[] { list, detail, create, floor, apartment, update },
            response => Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode));
    }
}
