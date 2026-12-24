using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Builds a fully wired maintenance controller over an isolated in-memory database for S18 coverage tests.
/// </summary>
internal sealed class MaintenanceExpenseTestContextCoverageS18
{
    /// <summary>The building scope shared by the S18 maintenance tests.</summary>
    public const string BuildingId = "b1";

    /// <summary>The financial month matching the maintenance record date.</summary>
    public const string Month = "2030-05";

    /// <summary>A maintenance record date inside <see cref="Month"/>.</summary>
    public const string Date = "2030-05-10";

    private readonly DbContextOptions<AppDbContext> _options;
    private readonly TargetMaintenanceService _maintenance;
    private readonly TargetFinanceReadService _finance;
    private readonly TargetExpenseRevenueWorkflowService _workflow;
    private readonly TargetAccountIdentityResolver _identity;
    private readonly TargetNotificationsService _notifications;

    /// <summary>Gets the audit logger mock handed to the controller.</summary>
    public Mock<IAuditLogger> Audit { get; } = new();

    /// <summary>Gets the account identifier the signed-in principal resolves to.</summary>
    public Guid ActorId { get; } = Guid.NewGuid();

    /// <summary>Gets the maintenance service backed by the in-memory database.</summary>
    public TargetMaintenanceService Maintenance => _maintenance;

    /// <summary>Gets the notifications service backed by the in-memory database.</summary>
    public TargetNotificationsService Notifications => _notifications;

    /// <summary>Creates the shared context with real services over one in-memory database.</summary>
    public MaintenanceExpenseTestContextCoverageS18()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var factory = new TestDbContextFactoryCoverageS18(_options);
        _maintenance = new TargetMaintenanceService(factory);
        _finance = new TargetFinanceReadService(factory);
        _workflow = new TargetExpenseRevenueWorkflowService(factory, TimeProvider.System);
        _identity = new TargetAccountIdentityResolver(factory);
        _notifications = new TargetNotificationsService(factory);
        Audit.Setup(logger => logger.LogAsync(
                It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
    }

    /// <summary>Seeds a building, apartment, admin account and optional finance data.</summary>
    public async Task SeedAsync(
        bool createPeriod = true, params (string Id, string Name, bool Active)[] categories)
    {
        await using var db = new AppDbContext(_options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Apartments.Add(new ApartmentEntity
        {
            BuildingId = BuildingId, Id = "a1", Number = 1, FloorId = "f1"
        });
        var personId = Guid.NewGuid();
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Admin", CreatedAtUtc = DateTime.UtcNow
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = ActorId, PersonId = personId, AccountStatus = 1,
            SecurityStamp = "test", CreatedAtUtc = DateTime.UtcNow
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "building-admin", DisplayName = "Building Admin", IsActive = true
        });
        db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
        {
            RoleAssignmentId = Guid.NewGuid(), AccountId = ActorId, RoleKey = "building-admin",
            ScopeType = 1, ScopeBuildingId = BuildingId,
            ValidFromUtc = DateTime.UtcNow.AddDays(-1), GrantedAtUtc = DateTime.UtcNow
        });
        foreach (var category in categories)
        {
            db.FinancialCategories.Add(new FinancialCategoryEntity
            {
                BuildingId = BuildingId, Id = category.Id, Kind = "expense",
                Name = category.Name, IsActive = category.Active, SortOrder = 1
            });
        }

        if (createPeriod)
        {
            db.FinancialPeriods.Add(new FinancialPeriodEntity
            {
                PeriodId = Guid.NewGuid(), BuildingId = BuildingId, PeriodKey = Month,
                TimeZoneId = "UTC", Status = FinancialPeriodStatus.Open,
                StartsAtUtc = new DateTime(2030, 5, 1, 0, 0, 0, DateTimeKind.Utc),
                EndsAtUtc = new DateTime(2030, 6, 1, 0, 0, 0, DateTimeKind.Utc),
                CreatedAtUtc = DateTime.UtcNow
            });
        }

        await db.SaveChangesAsync();
    }

    /// <summary>Mutates the in-memory database and saves the change.</summary>
    public async Task MutateAsync(Func<AppDbContext, Task> mutate)
    {
        await using var db = new AppDbContext(_options);
        await mutate(db);
        await db.SaveChangesAsync();
    }

    /// <summary>Queries the in-memory database.</summary>
    public async Task<T> QueryAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var db = new AppDbContext(_options);
        return await query(db);
    }

    /// <summary>Creates a controller whose principal carries the requested building claim.</summary>
    public MaintenanceController CreateController(string? buildingId = BuildingId)
    {
        var controller = new MaintenanceController(
            _maintenance, _finance, _workflow, _identity, _notifications,
            Audit.Object, NullLogger<MaintenanceController>.Instance);
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, ActorId.ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new(ClaimTypes.Name, "admin")
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, authenticationType: "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private sealed class TestDbContextFactoryCoverageS18(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(new AppDbContext(options));
    }
}
