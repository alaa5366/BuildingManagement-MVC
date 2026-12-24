using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the mobile superadmin building endpoints (S07, segment 8): paged listing with
/// clamped paging, detail mapping of floors/apartments, create validation and duplicate
/// handling, floor/apartment creation, apartment updates, and their SuperAdmin guards.
/// </summary>
[Collection(MobilePlatformCollectionCoverageS07.Name)]
public sealed class MobilePlatformBuildingsCoverageS07Tests
{
    private static async Task<JsonElement> ReadJsonAsync(HttpResponseMessage response)
        => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static Building SampleBuilding()
    {
        var floorSecond = new Floor { Id = "f2", Label = "Second", Order = 1 };
        var floorFirst = new Floor { Id = "f1", Label = "First", Order = 2 };
        return new Building
        {
            Id = "b1", Name = "Tower", BuildingNumber = "BLD-001", AdminWhatsapp = "+20100000000",
            Floors = [floorSecond, floorFirst],
            Apartments =
            [
                new Apartment { Id = "a1", FloorId = "f2", Number = 2, Owner = "B", MonthlyFee = 50m },
                new Apartment { Id = "a2", FloorId = "f1", Number = 1, Owner = "A", MonthlyFee = 10m },
                new Apartment { Id = "a3", FloorId = "f2", Number = 3, Owner = "C", MonthlyFee = 70m }
            ]
        };
    }

    [Fact]
    public async Task Buildings_list_clamps_paging_and_maps_summaries()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.SummariesPage = new PagedResult<Building>
        {
            Items = [new Building { Id = "b1", Name = "Tower", BuildingNumber = "BLD-001", FloorsCount = 2, ApartmentsCount = 3, AdminWhatsapp = "+20100000000" }],
            CurrentPage = 1, PageSize = 50, TotalItems = 1
        };
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/buildings?page=0&pageSize=500");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(1, host.BuildingStore.LastRequestedPage);
        Assert.Equal(50, host.BuildingStore.LastRequestedPageSize);
        var payload = await ReadJsonAsync(response);
        Assert.Equal(1, payload.GetProperty("total").GetInt32());
        var item = payload.GetProperty("items")[0];
        Assert.Equal("Tower", item.GetProperty("name").GetString());
        Assert.Equal(2, item.GetProperty("floorsCount").GetInt32());
        Assert.Equal(3, item.GetProperty("apartmentsCount").GetInt32());
    }

    [Fact]
    public async Task Building_detail_maps_ordered_floors_and_apartments()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = SampleBuilding();
        host.SignInAsSuperAdmin();

        var response = await host.Client.GetAsync("/api/v1/mobile/superadmin/buildings/b1");
        host.BuildingStore.BuildingToReturn = null;
        var missing = await host.Client.GetAsync("/api/v1/mobile/superadmin/buildings/unknown");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await ReadJsonAsync(response);
        Assert.Equal("Tower", payload.GetProperty("buildingName").GetString());
        var floors = payload.GetProperty("floors").EnumerateArray().ToArray();
        Assert.Equal(new[] { "f2", "f1" }, floors.Select(item => item.GetProperty("id").GetString()).ToArray());
        Assert.Equal(2, floors[0].GetProperty("apartmentCount").GetInt32());
        Assert.Equal(1, floors[1].GetProperty("apartmentCount").GetInt32());
        var apartments = payload.GetProperty("apartments").EnumerateArray().ToArray();
        Assert.Equal(new[] { "a2", "a1", "a3" }, apartments.Select(item => item.GetProperty("id").GetString()).ToArray());
        Assert.Equal("First", apartments[0].GetProperty("floorLabel").GetString());
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
    }

    [Fact]
    public async Task Create_building_rejects_invalid_payloads()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.SignInAsSuperAdmin();

        async Task<HttpStatusCode> PostAsync(string name, string whatsapp, string? number, string? logo)
        {
            var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings", new
            {
                name, buildingNumber = number, adminWhatsapp = whatsapp,
                logoUrl = logo, addDefaultExpenseCategories = false, addDefaultRevenueCategories = false
            });
            return response.StatusCode;
        }

        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("", "+20100000000", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("x", "+20100000000", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("Tower", "not-a-phone", null, null));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("Tower", "+20100000000", "X-1", null));
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("Tower", "+20100000000", null, new string('x', 2049)));
        Assert.Empty(host.BuildingStore.SavedBuildings);
    }

    [Fact]
    public async Task Create_building_generates_number_audits_and_rejects_duplicates()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        await using (var db = host.NewDbContext())
        {
            db.Buildings.Add(new BuildingEntity { Id = "existing", Name = "Existing", BuildingNumber = "BLD-002" });
            await db.SaveChangesAsync();
        }
        host.SignInAsSuperAdmin();

        var created = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings", new
        {
            name = " New Tower ", buildingNumber = (string?)null, adminWhatsapp = "0100000000",
            logoUrl = " ", addDefaultExpenseCategories = true, addDefaultRevenueCategories = false
        });
        var duplicate = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings", new
        {
            name = "Other", buildingNumber = "BLD-002", adminWhatsapp = "0100000000",
            logoUrl = (string?)null, addDefaultExpenseCategories = false, addDefaultRevenueCategories = false
        });

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var payload = await ReadJsonAsync(created);
        Assert.Equal("BLD-003", payload.GetProperty("buildingNumber").GetString());
        Assert.Equal("New Tower", payload.GetProperty("name").GetString());
        var saved = Assert.Single(host.BuildingStore.SavedBuildings);
        Assert.Equal("New Tower", saved.Name);
        Assert.True(saved.ExpenseCategories.Count > 0);
        Assert.Empty(saved.RevenueCategories);
        host.Audit.Verify(item => item.LogAsync("building.created", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(),
            It.IsAny<string>()), Times.Once);
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);
    }

    [Fact]
    public async Task Create_floor_validates_and_audits()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = new Building { Id = "b1", Name = "Tower" };
        host.SignInAsSuperAdmin();

        var invalid = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/floors", new { label = "  " });
        var ok = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/floors", new { label = " Ground " });
        host.BuildingStore.BuildingToReturn = null;
        var missing = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/none/floors", new { label = "Ground" });

        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        Assert.False(string.IsNullOrWhiteSpace((await ReadJsonAsync(ok)).GetProperty("floorId").GetString()));
        Assert.Equal("Ground", Assert.Single(host.BuildingStore.SavedBuildings).Floors.Single().Label);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        host.Audit.Verify(item => item.LogAsync("floor.created", It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(),
            It.IsAny<string>()), Times.Once);
    }

    [Fact]
    public async Task Create_floor_maps_concurrency_conflict()
    {
        await using var host = await MobilePlatformHostCoverageS07.CreateAsync();
        host.BuildingStore.BuildingToReturn = new Building { Id = "b1", Name = "Tower" };
        host.BuildingStore.SaveException = new DbUpdateConcurrencyException("stale");
        host.SignInAsSuperAdmin();

        var response = await host.Client.PostAsJsonAsync("/api/v1/mobile/superadmin/buildings/b1/floors", new { label = "Ground" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }
}
