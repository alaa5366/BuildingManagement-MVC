using System.Reflection;
using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the session-facing surface of AccountController: the logout sign-out,
/// the guards on that action, and the session-backed role-context selection checks
/// (missing, expired, malformed and valid pending selections).
/// </summary>
public sealed class AccountControllerSessionTests
{
    private const string RoleContextTokenKey = "role_ctx_token";
    private const string RoleContextPendingPrefix = "role_ctx_";

    [Fact]
    public async Task Logout_SignsOutTheCookieScheme_AndRedirectsToLoginChoice()
    {
        var (controller, authentication, httpContext) = CreateController();

        var result = await controller.Logout();

        authentication.Verify(
            a => a.SignOutAsync(
                httpContext,
                CookieAuthenticationDefaults.AuthenticationScheme,
                It.IsAny<AuthenticationProperties>()),
            Times.Once);
        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("LoginChoice", redirect.ActionName);
    }

    [Fact]
    public void Logout_IsPostOnlyAndValidatesTheAntiForgeryToken()
    {
        var method = typeof(AccountController).GetMethod(nameof(AccountController.Logout));

        Assert.NotNull(method);
        var logout = method!;
        Assert.NotNull(logout.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(logout.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    [Fact]
    public void ChooseContext_Get_WithMalformedSessionPayload_RedirectsToTheUnifiedLogin()
    {
        var (controller, _, _) = CreateController();
        controller.HttpContext.Session.SetString("ctx_token-1", "{not valid json");

        var result = controller.ChooseContext("token-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task SelectRoleContext_Get_WithAnExpiredPendingSelection_RedirectsAndRemovesIt()
    {
        var (controller, _, _) = CreateController();
        var session = controller.HttpContext.Session;
        var token = StorePendingSelection(session, PendingSelection(DateTimeOffset.UtcNow.AddMinutes(-1)));

        var result = await controller.SelectRoleContext();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(session.GetString(RoleContextPendingPrefix + token));
    }

    [Fact]
    public async Task SelectRoleContext_Get_WithMalformedPendingSelection_RedirectsAndRemovesIt()
    {
        var (controller, _, _) = CreateController();
        var session = controller.HttpContext.Session;
        var token = Guid.NewGuid().ToString("N");
        session.SetString(RoleContextTokenKey, token);
        session.SetString(RoleContextPendingPrefix + token, "{broken");

        var result = await controller.SelectRoleContext();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(session.GetString(RoleContextPendingPrefix + token));
    }

    [Fact]
    public async Task SelectRoleContext_Get_WithAValidPendingSelection_ShowsTheChoices()
    {
        var (controller, _, _) = CreateController();
        var token = StorePendingSelection(controller.HttpContext.Session, PendingSelection());

        var result = await controller.SelectRoleContext();

        var view = Assert.IsType<ViewResult>(result);
        var vm = Assert.IsType<RoleContextSelectionVm>(view.Model);
        Assert.Equal(token, vm.SessionToken);
        Assert.Equal(2, vm.Contexts.Count);
        Assert.All(vm.Contexts, option => Assert.Equal("tenantbilling", option.Role));
    }

    private static string StorePendingSelection(ISession session, PendingRoleContexts pending)
    {
        var token = Guid.NewGuid().ToString("N");
        session.SetString(RoleContextTokenKey, token);
        session.SetString(RoleContextPendingPrefix + token, JsonSerializer.Serialize(pending));
        return token;
    }

    private static PendingRoleContexts PendingSelection(DateTimeOffset? expiresAt = null) => new()
    {
        Contexts = ValidContexts(),
        ThrottleKey = "throttle-key",
        ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5)
    };

    private static List<AuthResult> ValidContexts() => new()
    {
        new AuthResult
        {
            Success = true,
            Uid = Guid.NewGuid().ToString("D"),
            Role = "tenantbilling",
            UsesTargetIdentity = true,
            TenantId = Guid.NewGuid(),
            TenantRole = "owner",
            TenantName = "Tenant A"
        },
        new AuthResult
        {
            Success = true,
            Uid = Guid.NewGuid().ToString("D"),
            Role = "tenantbilling",
            UsesTargetIdentity = true,
            TenantId = Guid.NewGuid(),
            TenantRole = "viewer",
            TenantName = "Tenant B"
        }
    };

    private static (AccountController Controller, Mock<IAuthenticationService> Authentication, HttpContext HttpContext)
        CreateController()
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("account-session-" + Guid.NewGuid().ToString("N"))
            .Options;
        var factory = new TestDbContextFactory(options);
        var buildings = new BuildingsService(
            new BuildingSqlStore(factory, NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

        var controller = new AccountController(
            identityAuth: new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance),
            buildings: buildings,
            throttle: new LoginThrottle(new MemoryCache(new MemoryCacheOptions())),
            twoFactor: new TwoFactorService(
                factory, new AesEncryptionService(configuration), NullLogger<TwoFactorService>.Instance),
            qrGenerator: new QrGeneratorService(),
            targetQr: null!,
            settings: null!,
            roleContexts: new RoleContextSelectionService(buildings),
            logger: NullLogger<AccountController>.Instance);

        var authentication = new Mock<IAuthenticationService>();
        authentication
            .Setup(a => a.SignOutAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(), It.IsAny<AuthenticationProperties>()))
            .Returns(Task.CompletedTask);

        var httpContext = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection()
                .AddSingleton(authentication.Object)
                .BuildServiceProvider()
        };
        httpContext.Features.Set<ISessionFeature>(new SessionFeature { Session = new TestSession() });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        controller.Url = new Mock<IUrlHelper>().Object;
        return (controller, authentication, httpContext);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }

    private sealed class SessionFeature : ISessionFeature
    {
        public ISession Session { get; set; } = null!;
    }

    private sealed class TestSession : ISession
    {
        private readonly Dictionary<string, byte[]> _values = new(StringComparer.Ordinal);

        public bool IsAvailable => true;
        public string Id { get; } = Guid.NewGuid().ToString("N");
        public IEnumerable<string> Keys => _values.Keys;

        public void Clear() => _values.Clear();
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task LoadAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public void Remove(string key) => _values.Remove(key);
        public void Set(string key, byte[] value) => _values[key] = value;
        public bool TryGetValue(string key, out byte[] value) => _values.TryGetValue(key, out value!);
    }
}
