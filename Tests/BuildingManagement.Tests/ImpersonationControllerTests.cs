using System.Reflection;
using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class ImpersonationControllerTests
{
    private static List<Claim> Restore(AdminBackupData backup, bool stillImpersonating)
    {
        var controller = new ImpersonationController(null!, null!, NullLogger<ImpersonationController>.Instance);
        var method = typeof(ImpersonationController).GetMethod(
            "BuildBackupClaims",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        return (List<Claim>)method.Invoke(controller, new object[] { backup, stillImpersonating })!;
    }

    [Fact]
    public void Returning_from_resident_to_impersonated_admin_restores_building_scope_and_original_actor()
    {
        const string buildingId = "building-a";
        const string superAdminId = "11111111-1111-1111-1111-111111111111";
        const string adminPermission = "residents.manage";

        var claims = Restore(new AdminBackupData
        {
            Uid = superAdminId,
            Name = "Root",
            Email = "root@example.test",
            Role = "admin",
            BuildingId = buildingId,
            BuildingIds = new List<string>(),
            Permissions = new List<string> { adminPermission },
            ImpersonationActorUid = superAdminId,
            ImpersonationActorRole = "superadmin",
            ImpersonationActorEmail = "root@example.test",
            ImpersonationActorPermissions = "[]",
            ImpersonationActorTwoFactorVerified = "true",
            SecurityStamp = "root-stamp",
            ImpersonationActorSecurityStamp = "root-stamp",
            TwoFactorVerified = true
        }, stillImpersonating: true);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Assert.Equal("admin", principal.FindFirst(ClaimTypes.Role)?.Value);
        Assert.Equal("true", principal.FindFirst("targetIdentityAccount")?.Value);
        Assert.Equal("root-stamp", principal.FindFirst("securityStamp")?.Value);
        Assert.Contains(principal.FindAll("buildingId"), claim => claim.Value == buildingId);
        Assert.Equal(adminPermission, principal.FindFirst("perm")?.Value);
        Assert.Equal("true", principal.FindFirst("impersonated")?.Value);
        Assert.Equal(superAdminId, principal.FindFirst("impersonationActorUid")?.Value);
        Assert.Equal("superadmin", principal.FindFirst("impersonationActorRole")?.Value);
        Assert.Equal(buildingId, principal.FindFirst("impersonationTargetBuildingId")?.Value);
        Assert.Equal("true", principal.FindFirst("twoFactorVerified")?.Value);
    }

    [Fact]
    public void Returning_from_admin_to_original_superadmin_clears_impersonation_context()
    {
        const string superAdminId = "22222222-2222-2222-2222-222222222222";

        var claims = Restore(new AdminBackupData
        {
            Uid = superAdminId,
            Name = "Root",
            Email = "root@example.test",
            Role = "superadmin",
            BuildingId = "building-a",
            SecurityStamp = "original-superadmin-stamp",
            ImpersonationActorSecurityStamp = "original-superadmin-stamp",
            TwoFactorVerified = true
        }, stillImpersonating: false);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Assert.Equal("superadmin", principal.FindFirst(ClaimTypes.Role)?.Value);
        Assert.Equal("true", principal.FindFirst("targetIdentityAccount")?.Value);
        Assert.Equal("original-superadmin-stamp", principal.FindFirst("securityStamp")?.Value);
        Assert.Null(principal.FindFirst("impersonated"));
        Assert.Null(principal.FindFirst("impersonationActorUid"));
        Assert.Null(principal.FindFirst("impersonationTargetBuildingId"));
    }

    [Fact]
    public void Returning_to_original_admin_restores_canonical_identity_and_security_stamp()
    {
        var claims = Restore(new AdminBackupData
        {
            Uid = "44444444-4444-4444-4444-444444444444",
            Name = "Building Admin",
            Email = "admin@example.test",
            Role = "admin",
            BuildingId = "building-a",
            BuildingIds = new List<string> { "building-a" },
            Permissions = new List<string> { "residents.manage" },
            SecurityStamp = "admin-security-stamp",
            ImpersonationActorSecurityStamp = "superadmin-security-stamp",
            TwoFactorVerified = true
        }, stillImpersonating: false);

        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));

        Assert.Equal("admin", principal.FindFirst(ClaimTypes.Role)?.Value);
        Assert.Equal("true", principal.FindFirst("targetIdentityAccount")?.Value);
        Assert.Equal("admin-security-stamp", principal.FindFirst("securityStamp")?.Value);
        Assert.NotEqual("superadmin-security-stamp", principal.FindFirst("securityStamp")?.Value);
        Assert.Null(principal.FindFirst("impersonated"));
        Assert.Contains(principal.FindAll("buildingId"), claim => claim.Value == "building-a");
        Assert.Contains(principal.FindAll("perm"), claim => claim.Value == "residents.manage");
    }

    [Theory]
    [InlineData("admin")]
    [InlineData("superadmin")]
    public void Entering_nested_impersonation_captures_current_identity_security_stamp(string role)
    {
        const string accountId = "33333333-3333-3333-3333-333333333333";
        const string stamp = "current-account-security-stamp";
        var controller = new ImpersonationController(null!, null!, NullLogger<ImpersonationController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity(new[]
                    {
                        new Claim(ClaimTypes.NameIdentifier, accountId),
                        new Claim(ClaimTypes.Name, "Operator"),
                        new Claim(ClaimTypes.Email, "operator@example.test"),
                        new Claim(ClaimTypes.Role, role),
                        new Claim("securityStamp", stamp),
                        new Claim("tenant_id", "44444444-4444-4444-4444-444444444444"),
                        new Claim("twoFactorVerified", "true")
                    }, "test"))
                }
            }
        };
        var claims = new List<Claim>();
        var method = typeof(ImpersonationController).GetMethod(
            "AddImpersonationActorClaims",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        method.Invoke(controller, new object?[] { claims, "building-a", "apartment-a" });

        Assert.Equal(stamp, claims.Single(claim => claim.Type == "impersonationActorSecurityStamp").Value);
        Assert.Equal("44444444-4444-4444-4444-444444444444", claims.Single(claim => claim.Type == "impersonationActorTenantId").Value);
    }

    [Fact]
    public void Restoring_an_impersonation_context_restores_selected_tenant_and_nested_actor_tenant()
    {
        var controller = new ImpersonationController(null!, null!, NullLogger<ImpersonationController>.Instance);
        var method = typeof(ImpersonationController).GetMethod(
            "BuildBackupClaims",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var tenantId = "55555555-5555-5555-5555-555555555555";
        var actorTenantId = "66666666-6666-6666-6666-666666666666";
        var backup = new AdminBackupData
        {
            Uid = "account-id",
            Name = "Operator",
            Email = "operator@example.test",
            Role = "admin",
            TenantId = tenantId,
            ImpersonationActorTenantId = actorTenantId,
            BuildingId = "building-a",
            BuildingIds = new List<string> { "building-a" },
            ImpersonationActorUid = "root-account",
            ImpersonationActorRole = "admin"
        };

        var claims = (List<Claim>)method.Invoke(controller, new object?[] { backup, true })!;

        Assert.Equal(tenantId, claims.Single(claim => claim.Type == "tenant_id").Value);
        Assert.Equal(actorTenantId, claims.Single(claim => claim.Type == "impersonationActorTenantId").Value);
    }

    [Fact]
    public void Resident_impersonation_carries_the_target_building_tenant()
    {
        var tenantId = Guid.Parse("77777777-7777-7777-7777-777777777777");
        var controller = new ImpersonationController(null!, null!, NullLogger<ImpersonationController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity())
                }
            }
        };
        var method = typeof(ImpersonationController).GetMethod(
            "BuildResidentClaims",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var building = new BuildingManagementMvc.Models.Building { Id = "building-a", TenantId = tenantId };
        var apartment = new BuildingManagementMvc.Models.Apartment { Id = "apartment-a", Number = 12, Owner = "Resident" };

        var claims = (List<Claim>)method.Invoke(controller, new object[] { building, apartment, "admin-account" })!;

        Assert.Equal(tenantId.ToString("D"), claims.Single(claim => claim.Type == "tenant_id").Value);
        Assert.Equal("building-a", claims.Single(claim => claim.Type == "buildingId").Value);
        Assert.Equal("apartment-a", claims.Single(claim => claim.Type == "apartmentId").Value);
    }

    [Fact]
    public void Resident_impersonation_does_not_invent_tenant_for_unassigned_building()
    {
        var controller = new ImpersonationController(null!, null!, NullLogger<ImpersonationController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext
                {
                    User = new ClaimsPrincipal(new ClaimsIdentity())
                }
            }
        };
        var method = typeof(ImpersonationController).GetMethod(
            "BuildResidentClaims",
            BindingFlags.Instance | BindingFlags.NonPublic)!;
        var building = new BuildingManagementMvc.Models.Building { Id = "unassigned-building" };
        var apartment = new BuildingManagementMvc.Models.Apartment { Id = "apartment-a", Number = 12 };

        var claims = (List<Claim>)method.Invoke(controller, new object[] { building, apartment, "admin-account" })!;

        Assert.DoesNotContain(claims, claim => claim.Type == "tenant_id");
    }

    [Fact]
    public void Backup_stack_survives_separate_https_requests_and_restores_admin_before_superadmin()
    {
        var provider = DataProtectionProvider.Create("ImpersonationControllerTests.NestedCookieFlow");
        var service = new ImpersonationService(
            null!,
            NullLogger<ImpersonationService>.Instance,
            provider);

        static DefaultHttpContext NewRequest(string? cookie = null)
        {
            var context = new DefaultHttpContext();
            context.Request.Scheme = "https";
            context.Request.Host = new HostString("example.test");
            if (!string.IsNullOrWhiteSpace(cookie))
                context.Request.Headers.Cookie = cookie;
            return context;
        }

        static string GetRequestCookie(DefaultHttpContext responseContext)
        {
            var setCookie = Assert.Single(responseContext.Response.Headers.SetCookie.ToArray())
                ?? throw new InvalidOperationException("Expected a Set-Cookie response header.");
            Assert.Contains("Path=/", setCookie, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("Secure", setCookie, StringComparison.OrdinalIgnoreCase);
            var pair = setCookie.Split(';', 2)[0];
            Assert.StartsWith("bm_admin_backup_stack=", pair, StringComparison.Ordinal);
            return pair;
        }

        // Request 1: SuperAdmin enters Admin.
        var request1 = NewRequest();
        Assert.True(service.PushBackup(request1, new AdminBackupData { Role = "superadmin", Uid = "root" }));
        var cookie1 = GetRequestCookie(request1);

        // Request 2: Admin enters Resident. This is a fresh HttpContext,
        // so only the browser cookie can carry the first backup layer.
        var request2 = NewRequest(cookie1);
        Assert.Equal(1, service.StackDepth(request2));
        Assert.True(service.PushBackup(request2, new AdminBackupData { Role = "admin", Uid = "root" }));
        var cookie2 = GetRequestCookie(request2);
        Assert.Equal(2, service.StackDepth(request2));

        // Request 3: Resident exits and must return to Admin.
        var request3 = NewRequest(cookie2);
        Assert.Equal(2, service.StackDepth(request3));
        var restoredAdmin = service.PopBackup(request3);
        Assert.Equal("admin", restoredAdmin?.Role);
        Assert.Equal(1, service.StackDepth(request3));
        var cookie3 = GetRequestCookie(request3);

        // Request 4: Admin exits and returns to SuperAdmin.
        var request4 = NewRequest(cookie3);
        Assert.Equal(1, service.StackDepth(request4));
        var restoredSuperAdmin = service.PopBackup(request4);
        Assert.Equal("superadmin", restoredSuperAdmin?.Role);
        Assert.Equal(0, service.StackDepth(request4));
        var deleteCookie = Assert.Single(request4.Response.Headers.SetCookie.ToArray());
        Assert.StartsWith("bm_admin_backup_stack=", deleteCookie, StringComparison.Ordinal);
        Assert.Contains("expires=", deleteCookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Path=/", deleteCookie, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Backup_stack_refuses_a_sixth_layer_without_losing_existing_return_contexts()
    {
        var service = new ImpersonationService(
            null!,
            NullLogger<ImpersonationService>.Instance,
            DataProtectionProvider.Create("ImpersonationControllerTests"));
        var context = new DefaultHttpContext();

        for (var index = 0; index < 5; index++)
            Assert.True(service.PushBackup(context, new AdminBackupData { Role = $"role-{index}" }));

        Assert.False(service.PushBackup(context, new AdminBackupData { Role = "overflow" }));
        Assert.Equal(5, service.StackDepth(context));
        Assert.Equal("role-4", service.PeekBackup(context)?.Role);
    }

    private static BuildingsService CreateBuildingsService()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("impersonation-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        return new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
    }

    private static ImpersonationController CreateController(BuildingsService buildings, string role, string? buildingId = null)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new ImpersonationController(buildings, null!, NullLogger<ImpersonationController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            httpContext, new Moq.Mock<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>().Object);
        return controller;
    }

    [Fact]
    public async Task EnterResidentWallet_AsAdminWithoutABuildingClaim_ReturnsNotFound()
    {
        var controller = CreateController(CreateBuildingsService(), "admin");

        var result = await controller.EnterResidentWallet("apt-1");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task EnterResidentWallet_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var controller = CreateController(CreateBuildingsService(), "superadmin");

        var result = await controller.EnterResidentWallet("apt-1", "missing-building");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task EnterResidentWallet_ForAnUnknownApartment_ReturnsNotFound()
    {
        var buildings = CreateBuildingsService();
        await buildings.SaveFullAsync(new BuildingManagementMvc.Models.Building
        {
            Id = "b1", Name = "Tower",
            Floors = [new BuildingManagementMvc.Models.Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new BuildingManagementMvc.Models.Apartment { Id = "a1", FloorId = "f1", Number = 1 }]
        });
        var controller = CreateController(buildings, "admin", buildingId: "b1");

        var result = await controller.EnterResidentWallet("missing-apt");

        Assert.IsType<NotFoundResult>(result);
    }

    private static ImpersonationController CreateControllerWithSignIn(
        BuildingsService buildings, ImpersonationService service, string role,
        string? buildingId = null, bool impersonated = false)
    {
        var authentication = new Mock<Microsoft.AspNetCore.Authentication.IAuthenticationService>();
        authentication.Setup(a => a.SignInAsync(It.IsAny<HttpContext>(), It.IsAny<string>(),
                It.IsAny<ClaimsPrincipal>(), It.IsAny<Microsoft.AspNetCore.Authentication.AuthenticationProperties>()))
            .Returns(Task.CompletedTask);
        authentication.Setup(a => a.SignOutAsync(It.IsAny<HttpContext>(), It.IsAny<string>(),
                It.IsAny<Microsoft.AspNetCore.Authentication.AuthenticationProperties>()))
            .Returns(Task.CompletedTask);
        var services = new ServiceCollection()
            .AddSingleton(authentication.Object)
            .BuildServiceProvider();

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")),
            new(ClaimTypes.Name, "Operator"),
            new(ClaimTypes.Role, role)
        };
        if (buildingId is not null) claims.Add(new Claim("buildingId", buildingId));
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "TestAuth"))
        };
        var controller = new ImpersonationController(
            buildings, service, NullLogger<ImpersonationController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new Microsoft.AspNetCore.Mvc.ViewFeatures.TempDataDictionary(
            httpContext, new Mock<Microsoft.AspNetCore.Mvc.ViewFeatures.ITempDataProvider>().Object);
        controller.Url = new Mock<Microsoft.AspNetCore.Mvc.IUrlHelper>().Object;
        return controller;
    }

    private static ImpersonationService CreateImpersonationService()
    {
        var audit = new Mock<IAuditLogger>();
        audit.Setup(logger => logger.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
                It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);
        return new ImpersonationService(audit.Object, NullLogger<ImpersonationService>.Instance,
            DataProtectionProvider.Create("ImpersonationControllerTests"));
    }

    [Fact]
    public async Task Exit_WhenNotImpersonating_SignsOutAndRedirectsToTheLoginChoice()
    {
        var service = CreateImpersonationService();
        var controller = CreateControllerWithSignIn(CreateBuildingsService(), service, "admin", "b1");

        var result = await controller.Exit();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("LoginChoice", redirect.ActionName);
        Assert.Equal("Account", redirect.ControllerName);
    }

    [Fact]
    public async Task Exit_AfterImpersonation_ReturnsToThePreviousSuperAdmin()
    {
        var service = CreateImpersonationService();
        var controller = CreateControllerWithSignIn(CreateBuildingsService(), service, "resident", "b1", impersonated: true);
        Assert.True(service.PushBackup(controller.HttpContext, new AdminBackupData
        {
            Uid = Guid.NewGuid().ToString("D"), Name = "Root", Role = "superadmin", BuildingId = "b1"
        }));

        var result = await controller.Exit();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("SuperAdminHome", redirect.ControllerName);
    }

    [Fact]
    public async Task EnterBuildingAdmin_ForAnUnknownBuilding_ReturnsNotFound()
    {
        var controller = CreateControllerWithSignIn(
            CreateBuildingsService(), CreateImpersonationService(), "superadmin");

        var result = await controller.EnterBuildingAdmin("missing-building");

        Assert.IsType<NotFoundResult>(result);
    }

    [Fact]
    public async Task EnterBuildingAdmin_ForABuilding_RedirectsToTheAdminHome()
    {
        var buildings = CreateBuildingsService();
        await buildings.SaveFullAsync(new BuildingManagementMvc.Models.Building { Id = "b1", Name = "Tower" });
        var controller = CreateControllerWithSignIn(buildings, CreateImpersonationService(), "superadmin");

        var result = await controller.EnterBuildingAdmin("b1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("AdminHome", redirect.ControllerName);
    }

    [Fact]
    public async Task EnterResidentWallet_ForASeededApartment_RedirectsToTheWallet()
    {
        var buildings = CreateBuildingsService();
        await buildings.SaveFullAsync(new BuildingManagementMvc.Models.Building
        {
            Id = "b1", Name = "Tower",
            Floors = [new BuildingManagementMvc.Models.Floor { Id = "f1", Label = "Ground", Order = 0 }],
            Apartments = [new BuildingManagementMvc.Models.Apartment { Id = "a1", FloorId = "f1", Number = 1 }]
        });
        var controller = CreateControllerWithSignIn(buildings, CreateImpersonationService(), "admin", "b1");

        var result = await controller.EnterResidentWallet("a1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentWallet", redirect.ControllerName);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
