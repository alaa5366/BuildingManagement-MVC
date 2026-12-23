using System.Security.Claims;
using System.Text;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the audit-log screen and its CSV export: role-based scoping, filter
/// pass-through, paging clamps and the permission guards.
/// </summary>
public sealed class AuditLogControllerTests
{
    private readonly Mock<IAuditLogger> _audit = new();
    private readonly BuildingsService _buildings;

    public AuditLogControllerTests()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("audit-log-" + Guid.NewGuid().ToString("N"))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
    }

    private AuditLogController CreateController(params (string Type, string Value)[] claims)
    {
        var controller = new AuditLogController(
            new AuditLogQueryService(_audit.Object), _buildings, NullLogger<AuditLogController>.Instance);
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext
            {
                User = new ClaimsPrincipal(new ClaimsIdentity(
                    claims.Select(claim => new Claim(claim.Type, claim.Value)), "TestAuth"))
            }
        };
        return controller;
    }

    private static PagedResult<AuditEntryDoc> Page(int page = 1, int pageSize = 50) => new()
    {
        CurrentPage = page,
        PageSize = pageSize,
        TotalItems = 0,
        Items = []
    };

    [Fact]
    public async Task Index_WithoutTheAuditPermission_Forbids()
    {
        var result = await CreateController((ClaimTypes.Role, "admin")).Index(null, null, null, null, null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_AsAdminWithoutABuildingClaim_Forbids()
    {
        var result = await CreateController(
            (ClaimTypes.Role, "admin"), ("perm", AdminPermissions.ViewAuditLogBuilding))
            .Index(null, null, null, null, null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task Index_AsResident_ScopesTheQueryToTheirOwnApartment()
    {
        var accountId = Guid.NewGuid().ToString("D");
        _audit.Setup(a => a.QueryPageAsync(
                "b1", "a1", accountId, null, null, null, null, 1, 50, null))
            .ReturnsAsync(Page());
        var controller = CreateController(
            (ClaimTypes.Role, "resident"), (ClaimTypes.NameIdentifier, accountId),
            ("buildingId", "b1"), ("apartmentId", "a1"), ("perm", AdminPermissions.ViewAuditLogOwn));

        var result = await controller.Index("OTHER", "OTHER", "OTHER", null, null, null, null);

        Assert.IsType<ViewResult>(result);
        Assert.Equal(false, controller.ViewBag.CanFilterByBuilding);
        Assert.Null(controller.ViewBag.SelectedUserId);
        _audit.VerifyAll();
    }

    [Fact]
    public async Task Index_AsSuperAdmin_PassesTheFiltersAndClampsPaging()
    {
        _audit.Setup(a => a.QueryPageAsync(
                "b1", "a1", "u1",
                new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                new DateTime(2026, 1, 31, 23, 59, 59, DateTimeKind.Utc).AddTicks(9999999),
                "wallet.update", "error",
                1, 200, new string('c', 100)))
            .ReturnsAsync(Page(1, 200));
        var controller = CreateController((ClaimTypes.Role, "superadmin"));

        var result = await controller.Index(
            "b1", "a1", "u1", "wallet.update", "error", "2026-01-01", "2026-01-31",
            page: 0, pageSize: 500, correlationId: new string('c', 150));

        Assert.IsType<ViewResult>(result);
        Assert.Equal(true, controller.ViewBag.CanFilterByBuilding);
        var routeValues = Assert.IsType<Dictionary<string, string?>>(controller.ViewBag.RouteValues);
        Assert.Equal("200", routeValues["pageSize"]);
        _audit.VerifyAll();
    }

    [Fact]
    public async Task ExportCsv_AsSuperAdmin_ReturnsTheEntries()
    {
        _audit.Setup(a => a.QueryAsync(
                null, null, null, null, null, null, null, 50000, null))
            .ReturnsAsync([
                new AuditEntryDoc
                {
                    Action = "wallet.update", Severity = "info", UserId = "u1", UserRole = "admin",
                    BuildingId = "b1", ApartmentId = "a1", CorrelationId = "corr-1",
                    CreatedAt = new DateTime(2026, 1, 1, 10, 0, 0, DateTimeKind.Utc)
                }
            ]);
        var controller = CreateController((ClaimTypes.Role, "superadmin"));

        var result = await controller.ExportCsv(null, null, null, null, null, null, null);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal("text/csv", file.ContentType);
        var text = Encoding.UTF8.GetString(file.FileContents);
        Assert.StartsWith("\uFEFF", text);
        Assert.Contains("wallet.update", text);
        Assert.Contains("corr-1", text);
    }

    [Fact]
    public async Task ExportCsv_AsAdminWithoutABuildingClaim_Forbids()
    {
        var result = await CreateController(
            (ClaimTypes.Role, "admin"), ("perm", AdminPermissions.ViewAuditLogBuilding))
            .ExportCsv(null, null, null, null, null, null, null);

        Assert.IsType<ForbidResult>(result);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
