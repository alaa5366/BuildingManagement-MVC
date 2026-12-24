using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.FileProviders;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Shared in-memory harness for the wallet controller coverage tests (segment S11).
/// Every test gets an isolated database and the controllers are wired to the real
/// services so their own branching, not mocked stand-ins, is exercised.
/// </summary>
public abstract class WalletControllersCoverageS11
{
    protected const string BuildingId = "building-1";
    protected const string ApartmentId = "apt-1";

    protected static string CurrentMonth => DateTime.UtcNow.ToString("yyyy-MM");

    protected readonly DbContextOptions<AppDbContext> Options;
    protected readonly Guid ActorAccountId = Guid.NewGuid();

    protected WalletControllersCoverageS11()
    {
        Options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("wallet-s11-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
    }

    protected IDbContextFactory<AppDbContext> Factory => new TestDbContextFactory(Options);

    protected TargetWalletReadService Wallet(IDbContextFactory<AppDbContext>? factory = null) =>
        new(factory ?? Factory);

    protected TargetDepositWorkflowService DepositWorkflow(IDbContextFactory<AppDbContext>? factory = null) =>
        new(factory ?? Factory, TimeProvider.System);

    protected TargetAccountIdentityResolver IdentityResolver(IDbContextFactory<AppDbContext>? factory = null) =>
        new(factory ?? Factory);

    protected TargetWalletAdjustmentWorkflowService AdjustmentWorkflow(IDbContextFactory<AppDbContext>? factory = null) =>
        new(factory ?? Factory, TimeProvider.System);

    protected WalletController CreateWalletController(
        TargetWalletReadService? wallet = null,
        TargetDepositWorkflowService? depositWorkflow = null,
        TargetAccountIdentityResolver? identity = null,
        TargetWalletAdjustmentWorkflowService? adjustment = null,
        TargetNotificationsService? notifications = null,
        Guid? userId = null)
    {
        var controller = new WalletController(
            depositWorkflow ?? DepositWorkflow(),
            wallet ?? Wallet(),
            identity ?? IdentityResolver(),
            adjustment ?? AdjustmentWorkflow(),
            notifications ?? new TargetNotificationsService(Factory),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<WalletController>.Instance);
        AttachContext(controller, userId);
        return controller;
    }

    protected ResidentWalletController CreateResidentController(
        TargetWalletReadService? wallet = null,
        TargetDepositWorkflowService? depositWorkflow = null,
        TargetAccountIdentityResolver? identity = null,
        Guid? userId = null)
    {
        var controller = new ResidentWalletController(
            wallet ?? Wallet(), depositWorkflow ?? DepositWorkflow(), identity ?? IdentityResolver());
        AttachContext(controller, userId);
        return controller;
    }

    private void AttachContext(Controller controller, Guid? userId)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, (userId ?? ActorAccountId).ToString("D")),
            new(ClaimTypes.Role, "admin"),
            new("buildingId", BuildingId),
            new("apartmentId", ApartmentId)
        };
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
    }

    protected async Task SeedBuildingAsync(
        bool includeApartment = true, bool deletedFloor = false, bool deletedApartment = false)
    {
        await using var db = new AppDbContext(Options);
        db.Buildings.Add(new BuildingEntity { Id = BuildingId, Name = "Tower", BuildingNumber = "1" });
        db.Floors.Add(new FloorEntity { BuildingId = BuildingId, Id = "floor-1", Label = "Ground", SortOrder = 0 });
        if (deletedFloor)
            db.Floors.Add(new FloorEntity
            {
                BuildingId = BuildingId, Id = "floor-deleted", Label = "Old", SortOrder = 1, IsDeleted = true
            });
        if (includeApartment)
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = BuildingId, Id = ApartmentId, Number = 1, FloorId = "floor-1", MonthlyFee = 100m
            });
        if (deletedApartment)
            db.Apartments.Add(new ApartmentEntity
            {
                BuildingId = BuildingId, Id = "apt-deleted", Number = 2, FloorId = "floor-1", IsDeleted = true
            });
        await db.SaveChangesAsync();
    }

    protected async Task SeedActorAsync(bool buildingAdmin = true, bool resident = true)
    {
        await using var db = new AppDbContext(Options);
        var person = new PersonEntity
        {
            PersonId = Guid.NewGuid(), DisplayName = "Actor", CreatedAtUtc = DateTime.UtcNow
        };
        db.Persons.Add(person);
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = ActorAccountId, PersonId = person.PersonId, AccountStatus = 1,
            SecurityStamp = Guid.NewGuid().ToString("N"), CreatedAtUtc = DateTime.UtcNow
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "resident", DisplayName = "Resident", IsSystemRole = true, IsActive = true
        });
        db.RoleDefinitions.Add(new RoleDefinitionEntity
        {
            RoleKey = "building-admin", DisplayName = "Building Administrator", IsSystemRole = true, IsActive = true
        });
        if (resident)
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = ActorAccountId, RoleKey = "resident",
                ScopeType = 2, ScopeBuildingId = BuildingId, ScopeApartmentId = ApartmentId,
                ValidFromUtc = DateTime.UtcNow.AddMinutes(-5), GrantedAtUtc = DateTime.UtcNow
            });
        if (buildingAdmin)
            db.UserRoleAssignments.Add(new UserRoleAssignmentEntity
            {
                RoleAssignmentId = Guid.NewGuid(), AccountId = ActorAccountId, RoleKey = "building-admin",
                ScopeType = 1, ScopeBuildingId = BuildingId,
                ValidFromUtc = DateTime.UtcNow.AddMinutes(-5), GrantedAtUtc = DateTime.UtcNow
            });
        await db.SaveChangesAsync();
    }

    protected async Task<Guid> SeedPeriodAsync(
        string periodKey,
        FinancialPeriodStatus status = FinancialPeriodStatus.Open,
        bool coversNow = false)
    {
        var now = DateTime.UtcNow;
        DateTime start;
        if (coversNow)
        {
            periodKey = now.ToString("yyyy-MM");
            start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        }
        else if (DateOnly.TryParseExact(periodKey + "-01", "yyyy-MM-dd",
                     System.Globalization.CultureInfo.InvariantCulture,
                     System.Globalization.DateTimeStyles.None, out var parsed))
        {
            start = parsed.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        }
        else
        {
            start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
        }

        await using var db = new AppDbContext(Options);
        var periodId = Guid.NewGuid();
        db.FinancialPeriods.Add(new FinancialPeriodEntity
        {
            PeriodId = periodId, BuildingId = BuildingId, PeriodKey = periodKey,
            TimeZoneId = "UTC", Status = status, StartsAtUtc = start, EndsAtUtc = start.AddMonths(1),
            CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
        return periodId;
    }

    protected async Task<Guid> SeedDepositAsync(
        Guid periodId,
        string apartmentId = ApartmentId,
        PaymentDepositStatus status = PaymentDepositStatus.Pending,
        decimal amount = 100m)
    {
        await using var db = new AppDbContext(Options);
        var depositId = Guid.NewGuid();
        db.PaymentDeposits.Add(new PaymentDepositEntity
        {
            PaymentDepositId = depositId, PeriodId = periodId, BuildingId = BuildingId,
            ApartmentId = apartmentId, Amount = amount, CurrencyCode = "EGP", Status = status,
            SubmittedAtUtc = DateTime.UtcNow, SourceSystem = "application",
            SourceKey = depositId.ToString("N")
        });
        await db.SaveChangesAsync();
        return depositId;
    }

    /// <summary>Seeds a building, an actor and a current open period, then submits a pending deposit.</summary>
    protected async Task<Guid> SeedPendingDepositViaWorkflowAsync()
    {
        await SeedBuildingAsync();
        await SeedActorAsync();
        var periodId = await SeedPeriodAsync(CurrentMonth, coversNow: true);
        return await DepositWorkflow().CreatePendingAsync(
            BuildingId, ApartmentId, periodId, ActorAccountId, 100m, "EGP", Guid.NewGuid().ToString("N"));
    }

    protected async Task SeedBuildingSettingsAsync(string currency = "EGP")
    {
        await using var db = new AppDbContext(Options);
        db.BuildingSettings.Add(new BuildingSettingsEntity { BuildingId = BuildingId, Currency = currency });
        await db.SaveChangesAsync();
    }

    /// <summary>A minimal valid 1x1 PNG accepted by the image sniffer.</summary>
    protected static byte[] ValidPng() => Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    protected sealed class FakeFormFile(byte[] bytes, long? length = null, bool throwOnOpen = false) : IFormFile
    {
        public string ContentType => "image/png";
        public string ContentDisposition => "form-data; name=\"file\"; filename=\"receipt.png\"";
        public IHeaderDictionary Headers { get; set; } = new HeaderDictionary();
        public long Length => length ?? bytes.LongLength;
        public string Name => "file";
        public string FileName => "receipt.png";

        public Stream OpenReadStream() => throwOnOpen
            ? throw new InvalidOperationException("The upload stream is unavailable.")
            : new MemoryStream(bytes, writable: false);

        public void CopyTo(Stream target) => target.Write(bytes);

        public Task CopyToAsync(Stream target, CancellationToken cancellationToken = default) =>
            target.WriteAsync(bytes, cancellationToken).AsTask();
    }

    protected sealed class FakeWebHostEnvironment : IWebHostEnvironment
    {
        public string ApplicationName { get; set; } = "BuildingManagement.Tests";
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();
        public string WebRootPath { get; set; } = "";
        public string EnvironmentName { get; set; } = "Development";
        public string ContentRootPath { get; set; } = Path.GetTempPath();
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    protected sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    /// <summary>A factory that faults on use so controller error handling can be exercised.</summary>
    protected sealed class ThrowingDbContextFactory(Exception exception) : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => throw exception;

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromException<AppDbContext>(exception);
    }
}
