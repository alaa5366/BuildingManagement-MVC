using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using System.Text.Json;

namespace BuildingManagement.Tests;

public class RoleContextSelectionServiceTests
{
    private sealed class FakeSession : ISession
    {
        private readonly Dictionary<string, byte[]> _store = new();
        public bool IsAvailable => true;
        public string Id { get; } = "test-session";
        public IEnumerable<string> Keys => _store.Keys;
        public void Clear() => _store.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _store.Remove(key);
        public void Set(string key, byte[] value) => _store[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _store.TryGetValue(key, out value!);
    }

    private sealed class FakeBuildingStore : BuildingSqlStore
    {
        public Building? BuildingToReturn;
        public FakeBuildingStore() : base(null!, null!) { }
        public override Task<Building?> GetByIdAsync(string id, CancellationToken ct = default) =>
            Task.FromResult(BuildingToReturn);
    }

    private static AuthResult Context(
        string role, string uid = "user-1", string? apartmentId = null,
        params string[] buildingIds) => new()
    {
        Success = true,
        Uid = uid,
        Role = role,
        Name = "User",
        UsesTargetIdentity = true,
        ApartmentId = apartmentId,
        BuildingIds = buildingIds.ToList()
    };

    private static RoleContextSelectionService CreateService(Building? building = null) =>
        new(new BuildingsService(new FakeBuildingStore { BuildingToReturn = building }, NullLoggerInstance()));

    private static Microsoft.Extensions.Logging.ILogger<BuildingsService> NullLoggerInstance() =>
        Microsoft.Extensions.Logging.Abstractions.NullLogger<BuildingsService>.Instance;

    [Fact]
    public void GetContextId_IncludesRoleScope()
    {
        Assert.Equal("resident:B1:A1", RoleContextSelectionService.GetContextId(Context("resident", apartmentId: "A1", buildingIds: "B1")));
        Assert.Equal("admin:user-1:B1", RoleContextSelectionService.GetContextId(Context("admin", buildingIds: "B1")));
        var tenantId = Guid.NewGuid();
        var tenant = Context("tenantbilling");
        tenant.TenantId = tenantId;
        Assert.Equal("tenantbilling:" + tenantId.ToString("D"), RoleContextSelectionService.GetContextId(tenant));
        Assert.Equal("superadmin", RoleContextSelectionService.GetContextId(Context("superadmin")));
    }

    [Fact]
    public void Start_StoresPendingContexts_AndGetReturnsThem()
    {
        var session = new FakeSession();
        var service = CreateService();
        var contexts = new List<AuthResult> { Context("resident", apartmentId: "A1", buildingIds: "B1"), Context("admin", buildingIds: "B1") };

        var token = service.Start(session, contexts, "acct:+201000000001");

        Assert.Equal(token, service.GetToken(session));
        var pending = service.Get(session, token);
        Assert.NotNull(pending);
        Assert.Equal(2, pending!.Contexts.Count);
        Assert.Equal("acct:+201000000001", pending.ThrottleKey);
    }

    [Fact]
    public void Get_WithUnknownToken_ReturnsNull()
    {
        var session = new FakeSession();
        var service = CreateService();
        var token = service.Start(session, new List<AuthResult> { Context("resident"), Context("admin") }, "k");

        Assert.Null(service.Get(session, Guid.NewGuid().ToString("N")));
        Assert.Null(service.Get(session, "not-a-token"));
    }

    [Fact]
    public void Get_WithSingleContext_RemovesAndReturnsNull()
    {
        var session = new FakeSession();
        var service = CreateService();
        var token = service.Start(session, new List<AuthResult> { Context("resident") }, "k");

        Assert.Null(service.Get(session, token));
        Assert.Null(session.GetString("role_ctx_" + token));
    }

    [Fact]
    public void Get_WithExpiredEntry_ReturnsNull()
    {
        var session = new FakeSession();
        var service = CreateService();
        var token = Guid.NewGuid().ToString("N");
        session.SetString("role_ctx_token", token);
        session.SetString("role_ctx_" + token, JsonSerializer.Serialize(new PendingRoleContexts
        {
            Contexts = new List<AuthResult> { Context("resident"), Context("admin") },
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(-1)
        }));

        Assert.Null(service.Get(session, token));
    }

    [Fact]
    public async Task BuildOptionsAsync_Resident_UsesBuildingAndApartmentLabels()
    {
        var building = new Building
        {
            Id = "B1",
            Name = "Tower",
            BuildingNumber = "BLD-1",
            Apartments = { new Apartment { Id = "A1", Number = 12 } }
        };
        var service = CreateService(building);

        var options = await service.BuildOptionsAsync(new List<AuthResult>
        {
            Context("resident", apartmentId: "A1", buildingIds: "B1")
        });

        var option = Assert.Single(options);
        Assert.Equal("resident", option.Role);
        Assert.Equal("Tower (BLD-1)", option.GroupTitle);
        Assert.Contains("12", option.Title);
    }

    [Fact]
    public async Task BuildOptionsAsync_AdminWithoutBuilding_IsSkipped()
    {
        var service = CreateService();

        var options = await service.BuildOptionsAsync(new List<AuthResult> { Context("admin") });

        Assert.Empty(options);
    }

    [Fact]
    public async Task BuildOptionsAsync_TenantBilling_UsesTenantFields()
    {
        var service = CreateService();
        var tenant = Context("tenantbilling");
        tenant.TenantId = Guid.NewGuid();
        tenant.TenantName = "Acme Tenant";
        tenant.TenantRole = "Owner";

        var options = await service.BuildOptionsAsync(new List<AuthResult> { tenant });

        var option = Assert.Single(options);
        Assert.Equal("tenantbilling", option.Role);
        Assert.Equal("Acme Tenant", option.GroupTitle);
        Assert.Equal("Owner", option.Title);
    }

    [Fact]
    public async Task BuildOptionsAsync_Resident_SortsApartmentsByNumberInsideEachBuilding()
    {
        var building = new Building
        {
            Id = "B1",
            Name = "Tower",
            BuildingNumber = "BLD-1",
            Apartments =
            {
                new Apartment { Id = "A12", Number = 12 },
                new Apartment { Id = "A3", Number = 3 }
            }
        };
        var service = CreateService(building);

        var options = await service.BuildOptionsAsync(new List<AuthResult>
        {
            Context("resident", apartmentId: "A12", buildingIds: "B1"),
            Context("resident", apartmentId: "A3", buildingIds: "B1")
        });

        Assert.Equal(new[] { "A3", "A12" }, options.Select(option => option.Id.Split(':').Last()));
    }
}
