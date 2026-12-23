using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the identity lookup endpoint: impersonation and role guards, validation
/// outcomes and the paged person/account responses scoped to the caller.
/// </summary>
public sealed class AccountLookupControllerTests
{
    private readonly DbContextOptions<AppDbContext> _options;

    public AccountLookupControllerTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("account-lookup-controller-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    [Fact]
    public async Task Search_WhenTheSessionIsImpersonated_Forbids()
    {
        var result = await CreateController(
                new Claim(ClaimTypes.Role, "superadmin"),
                new Claim("impersonated", "true"))
            .Search("ali");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Search_AsAdminWithoutABuildingClaim_Forbids()
    {
        var result = await CreateController(new Claim(ClaimTypes.Role, "admin"))
            .Search("ali");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Search_AsResident_Forbids()
    {
        var result = await CreateController(
                new Claim(ClaimTypes.Role, "resident"),
                new Claim("buildingId", "B1"))
            .Search("ali");

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Search_WithAnUnsupportedEntity_ReturnsBadRequest()
    {
        var result = await CreateController(new Claim(ClaimTypes.Role, "superadmin"))
            .Search("ali", entity: "spaceship");

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Search_ForTenantMembersWithoutATenantContext_ReturnsBadRequest()
    {
        var result = await CreateController(new Claim(ClaimTypes.Role, "superadmin"))
            .Search("ali", purpose: "tenant-member");

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Search_AsSuperAdminForPeople_ReturnsTheMatchingPage()
    {
        await SeedPersonAsync("Ali Hassan", "01000000001");
        await SeedPersonAsync("Mona Salem", "01000000002");

        var result = await CreateController(new Claim(ClaimTypes.Role, "superadmin"))
            .Search("Ali", entity: "person");

        var json = ReadJson(result);
        var items = json.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal("Ali Hassan", items[0].GetProperty("label").GetString());
        Assert.Equal("person", items[0].GetProperty("kind").GetString());
        Assert.Equal(1, json.GetProperty("page").GetInt32());
        Assert.False(json.GetProperty("hasMore").GetBoolean());
    }

    [Fact]
    public async Task Search_AsAdmin_IsScopedToItsOwnBuilding()
    {
        await SeedAccountAsync("Ali One", "B1");
        await SeedAccountAsync("Ali Two", "B2");

        var result = await CreateController(
                new Claim(ClaimTypes.Role, "admin"),
                new Claim("buildingId", "B1"))
            .Search("Ali");

        var json = ReadJson(result);
        var items = json.GetProperty("items");
        Assert.Equal(1, items.GetArrayLength());
        Assert.Equal("Ali One", items[0].GetProperty("label").GetString());
        var roles = items[0].GetProperty("roles").EnumerateArray()
            .Select(role => role.GetString() ?? string.Empty).ToArray();
        Assert.Contains("resident", roles);
    }

    private AccountLookupController CreateController(params Claim[] claims)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new AccountLookupController(
            new IdentityLookupService(new TestDbContextFactory(_options)))
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static JsonElement ReadJson(IActionResult result)
    {
        var json = Assert.IsType<JsonResult>(result);
        return JsonSerializer.SerializeToElement(json.Value);
    }

    private async Task SeedPersonAsync(string name, string phone)
    {
        await using var db = new AppDbContext(_options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = Guid.NewGuid(),
            DisplayName = name,
            PrimaryPhone = phone,
            IsArchived = false,
            CreatedAtUtc = DateTime.UtcNow
        });
        await db.SaveChangesAsync();
    }

    private async Task SeedAccountAsync(string name, string buildingId)
    {
        await using var db = new AppDbContext(_options);
        var person = new PersonEntity
        {
            PersonId = Guid.NewGuid(),
            DisplayName = name,
            PrimaryPhone = "01000000000",
            IsArchived = false,
            CreatedAtUtc = DateTime.UtcNow
        };
        var account = new UserAccountEntity
        {
            AccountId = Guid.NewGuid(),
            PersonId = person.PersonId,
            AccountStatus = 1,
            CreatedAtUtc = DateTime.UtcNow
        };
        db.Persons.Add(person);
        db.UserAccounts.Add(account);
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(),
            AccountId = account.AccountId,
            RoleKey = "resident",
            ScopeType = 2,
            ScopeBuildingId = buildingId,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1),
            GrantedAtUtc = DateTime.UtcNow.AddDays(-1)
        });
        await db.SaveChangesAsync();
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
