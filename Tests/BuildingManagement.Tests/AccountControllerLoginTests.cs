using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.ViewModels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the sign-in entry points and the role-context selection of AccountController:
/// unknown credentials must render the form again with an error, and an expired or
/// unknown selection token must never issue a session.
/// </summary>
public sealed class AccountControllerLoginTests
{
    private readonly DbContextOptions<AppDbContext> _options;
    private readonly BuildingsService _buildings;
    private readonly RoleContextSelectionService _roleContexts;

    public AccountControllerLoginTests()
    {
        _options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("account-login-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        _buildings = new BuildingsService(
            new BuildingSqlStore(new TestDbContextFactory(_options), NullLogger<BuildingSqlStore>.Instance),
            NullLogger<BuildingsService>.Instance);
        _roleContexts = new RoleContextSelectionService(_buildings);
    }

    private AccountController CreateController()
    {
        var factory = new TestDbContextFactory(_options);
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();
        var controller = new AccountController(
            identityAuth: new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance),
            buildings: _buildings,
            throttle: new LoginThrottle(new MemoryCache(new MemoryCacheOptions())),
            twoFactor: new TwoFactorService(factory, new AesEncryptionService(configuration),
                NullLogger<TwoFactorService>.Instance),
            qrGenerator: new QrGeneratorService(),
            targetQr: null!,
            settings: null!,
            roleContexts: _roleContexts,
            logger: NullLogger<AccountController>.Instance);

        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity())
        };
        httpContext.Features.Set<ISessionFeature>(new SessionFeature { Session = new TestSession() });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static void StoreContexts(ISession session, string token, params UserContext[] contexts) =>
        session.SetString("ctx_" + token, JsonSerializer.Serialize(new
        {
            Contexts = contexts,
            FullName = "Test User",
            ThrottleKey = "throttle-key"
        }));

    [Fact]
    public void LoginChoice_RedirectsToTheUnifiedLogin()
    {
        var result = CreateController().LoginChoice();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task LoginResident_Get_ReturnsTheView()
    {
        var result = await CreateController().LoginResident();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task LoginAdmin_Get_ReturnsTheView()
    {
        var result = await CreateController().LoginAdmin();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public void LoginSuperAdmin_Get_ReturnsTheView()
    {
        var result = CreateController().LoginSuperAdmin();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task UnifiedLogin_Get_ReturnsTheView()
    {
        var result = await Task.FromResult(CreateController().UnifiedLogin((string?)null));

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public async Task LoginResident_Post_WithAnUnknownBuilding_ShowsTheError()
    {
        var controller = CreateController();

        var result = await controller.LoginResident(new ResidentLoginVm
        {
            BuildingId = "missing-building", FloorId = "f1", AptId = "a1",
            Phone = "01000000001", Pin = "123456"
        });

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<ResidentLoginVm>(view.Model);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task LoginSuperAdmin_Post_WithUnknownCredentials_ShowsTheError()
    {
        var controller = CreateController();

        var result = await controller.LoginSuperAdmin(new SuperAdminLoginVm
        {
            Email = "nobody@example.invalid", Password = "wrong-password"
        });

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<SuperAdminLoginVm>(view.Model);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAnUnknownIdentifier_ShowsTheError()
    {
        var controller = CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = "01000000001", Credential = "123456"
        });

        var view = Assert.IsType<ViewResult>(result);
        Assert.IsType<UnifiedLoginVm>(view.Model);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task UnifiedLogin_Post_WithAPendingSecondFactor_RejectsAnInvalidCode()
    {
        var controller = CreateController();
        controller.HttpContext.Session.SetString("2fa_pending", JsonSerializer.Serialize(new
        {
            Result = new AuthResult { Uid = Guid.NewGuid().ToString("D"), Role = "admin" },
            ExpiresAt = DateTimeOffset.UtcNow.AddMinutes(5)
        }));

        var result = await controller.UnifiedLogin(new UnifiedLoginVm { TwoFactorCode = "000000" });

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal(true, controller.ViewBag.TwoFactorStep);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public void ChooseContext_Get_WithAnUnknownToken_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController();

        var result = controller.ChooseContext("unknown-token");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public void ChooseContext_Get_WithStoredContexts_ShowsTheChoice()
    {
        var controller = CreateController();
        StoreContexts(controller.HttpContext.Session, "token-1",
            new UserContext { Id = "ctx-1", Type = "resident", Title = "Resident" });

        var result = controller.ChooseContext("token-1");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("LoginChoice", view.ViewName);
        var vm = Assert.IsType<ChooseContextVm>(view.Model);
        Assert.Single(vm.Contexts);
        Assert.Equal("token-1", vm.SessionToken);
    }

    [Fact]
    public async Task ChooseContext_Post_WithAnUnknownToken_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController();

        var result = await controller.ChooseContext("unknown-token", "ctx-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task ChooseContext_Post_WithAnUnknownContext_RedirectsBackToTheChoice()
    {
        var controller = CreateController();
        StoreContexts(controller.HttpContext.Session, "token-1", new UserContext { Id = "ctx-1" });

        var result = await controller.ChooseContext("token-1", "missing-context");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.ChooseContext), redirect.ActionName);
    }

    [Fact]
    public async Task ChooseContext_Post_WithAStoredContext_ExpiresTheLegacyToken()
    {
        var controller = CreateController();
        StoreContexts(controller.HttpContext.Session, "token-1", new UserContext { Id = "ctx-1" });

        var result = await controller.ChooseContext("token-1", "ctx-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("ctx_token-1"));
    }

    [Fact]
    public async Task SelectRoleContext_Get_WithoutAPendingSelection_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController();

        var result = await controller.SelectRoleContext();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task SelectRoleContext_Post_WithoutAPendingSelection_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController();

        var result = await controller.SelectRoleContext("unknown-token", "ctx-1");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public void ChangePin_Get_WithoutAChallenge_RedirectsToTheLogin()
    {
        var result = CreateController().ChangePin();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public void ChangePin_Get_WithAValidChallenge_ReturnsTheForm()
    {
        var controller = CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", Guid.NewGuid().ToString("D"));
        session.SetString("resident_pin_change_stamp", "stamp");
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString());

        var result = controller.ChangePin();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public void ChangePin_Get_WithAnExpiredChallenge_RedirectsToTheLogin()
    {
        var controller = CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", Guid.NewGuid().ToString("D"));
        session.SetString("resident_pin_change_stamp", "stamp");
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() - 60).ToString());

        var result = controller.ChangePin();

        Assert.IsType<RedirectToActionResult>(result);
    }

    [Fact]
    public async Task ChangePin_Post_WithAMismatchedPin_ShowsTheError()
    {
        var controller = CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", Guid.NewGuid().ToString("D"));
        session.SetString("resident_pin_change_stamp", "stamp");
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString());

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "123456", ConfirmNewPin = "654321"
        });

        var view = Assert.IsType<ViewResult>(result);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task ChangePin_Post_WithAnUnknownAccount_ClearsTheChallengeAndRedirects()
    {
        var controller = CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("resident_pin_change_account", Guid.NewGuid().ToString("D"));
        session.SetString("resident_pin_change_stamp", "stamp");
        session.SetString("resident_pin_change_expires",
            (DateTimeOffset.UtcNow.ToUnixTimeSeconds() + 600).ToString());

        var result = await controller.ChangePin(new ResidentPinChangeVm
        {
            NewPin = "123456", ConfirmNewPin = "123456"
        });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("resident_pin_change_account"));
    }

    [Fact]
    public async Task SetPin_Get_WithAnInvalidToken_ShowsTheError()
    {
        var qrSecurity = new QrSecurityService(new TestDbContextFactory(_options),
            new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef"
            }).Build(),
            NullLogger<QrSecurityService>.Instance);

        var result = await CreateController().SetPin("invalid-token", qrSecurity);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(view.ViewData["Error"]);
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
