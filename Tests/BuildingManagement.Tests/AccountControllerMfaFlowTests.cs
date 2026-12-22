using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the two-factor session flows of AccountController: pending challenge handling,
/// setup-session expiry, recovery-code display and disable guards.
/// </summary>
public sealed class AccountControllerMfaFlowTests
{
    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("account-mfa-" + Guid.NewGuid().ToString("N"))
            .Options;

    private static IConfiguration CreateConfiguration() =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef"
            })
            .Build();

    private static AccountController CreateController(DbContextOptions<AppDbContext> options, string? role = null)
    {
        var factory = new TestDbContextFactory(options);
        var controller = new AccountController(
            identityAuth: new IdentityAccountAuthenticationService(
                factory, new BcryptPasswordHasher(), NullLogger<IdentityAccountAuthenticationService>.Instance),
            buildings: null!,
            throttle: new LoginThrottle(new MemoryCache(new MemoryCacheOptions())),
            twoFactor: new TwoFactorService(factory, new AesEncryptionService(CreateConfiguration()),
                NullLogger<TwoFactorService>.Instance),
            qrGenerator: new QrGeneratorService(),
            targetQr: null!,
            settings: null!,
            roleContexts: null!,
            logger: NullLogger<AccountController>.Instance);

        var claims = new List<Claim>();
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")));
            claims.Add(new Claim(ClaimTypes.Email, "admin@example.test"));
        }
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, role is null ? null : "TestAuth"))
        };
        httpContext.Features.Set<ISessionFeature>(new SessionFeature { Session = new TestSession() });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static string PendingSignInJson(DateTimeOffset? expiresAt = null) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            Result = new AuthResult { Uid = Guid.NewGuid().ToString("D"), Role = "admin" },
            ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5)
        });

    [Fact]
    public async Task VerifyTwoFactor_WithoutAPendingSignIn_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task VerifyTwoFactor_WithMalformedPendingState_ClearsItAndRedirects()
    {
        var controller = CreateController(CreateOptions());
        controller.HttpContext.Session.SetString("2fa_pending", "{not valid json");

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task VerifyTwoFactor_WithExpiredPendingState_ClearsItAndRedirects()
    {
        var controller = CreateController(CreateOptions());
        controller.HttpContext.Session.SetString("2fa_pending",
            PendingSignInJson(DateTimeOffset.UtcNow.AddMinutes(-1)));

        var result = await controller.VerifyTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task TwoFactorRecoveryCodes_ForAnonymousUser_Challenges()
    {
        var controller = CreateController(CreateOptions());

        var result = controller.TwoFactorRecoveryCodes();

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task TwoFactorRecoveryCodes_WithoutPendingCodes_RedirectsToSettings()
    {
        var controller = CreateController(CreateOptions(), "admin");

        var result = controller.TwoFactorRecoveryCodes();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.Equal("Settings", redirect.ControllerName);
    }

    [Fact]
    public async Task TwoFactorRecoveryCodes_WithValidCodes_RendersThem()
    {
        var controller = CreateController(CreateOptions(), "admin");
        controller.TempData["TwoFactorRecoveryCodes"] = "[\"code-1\",\"code-2\"]";

        var result = controller.TwoFactorRecoveryCodes();

        Assert.IsType<ViewResult>(result);
        Assert.Equal(2, ((List<string>)controller.ViewBag.Codes).Count);
    }

    [Fact]
    public async Task TwoFactorRecoveryCodes_WithInvalidJson_RedirectsToSettings()
    {
        var controller = CreateController(CreateOptions(), "admin");
        controller.TempData["TwoFactorRecoveryCodes"] = "{broken";

        var result = controller.TwoFactorRecoveryCodes();

        Assert.IsType<RedirectToActionResult>(result);
    }

    [Fact]
    public async Task TwoFactorSetup_WithValidSetupSession_RendersTheProvisioningQr()
    {
        var controller = CreateController(CreateOptions(), "admin");
        controller.HttpContext.Session.SetString("2fa_setup_secret", "JBSWY3DPEHPK3PXP");
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.TwoFactorSetup();

        Assert.IsType<ViewResult>(result);
        Assert.Equal("JBSWY3DPEHPK3PXP", (string)controller.ViewBag.Secret);
        Assert.StartsWith("data:image/png;base64,", (string)controller.ViewBag.QrDataUri);
        Assert.False((bool)controller.ViewBag.MandatoryEnrollment);
    }

    [Fact]
    public async Task TwoFactorSetup_WithExpiredSetupSession_RedirectsToSettings()
    {
        var controller = CreateController(CreateOptions(), "admin");
        controller.HttpContext.Session.SetString("2fa_setup_secret", "JBSWY3DPEHPK3PXP");
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(-1).ToUnixTimeSeconds().ToString());

        var result = await controller.TwoFactorSetup();

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_setup_secret"));
    }

    [Fact]
    public async Task EnableTwoFactor_WithoutASetupSession_RedirectsToSettings()
    {
        var controller = CreateController(CreateOptions(), "admin");

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Own", redirect.ActionName);
        Assert.NotNull(controller.TempData["Error"]);
    }

    [Fact]
    public async Task EnableTwoFactor_WithAnInvalidCode_ShowsTheSetupViewAgain()
    {
        var controller = CreateController(CreateOptions(), "admin");
        controller.HttpContext.Session.SetString("2fa_setup_secret", "JBSWY3DPEHPK3PXP");
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm { Code = "000000" });

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("TwoFactorSetup", view.ViewName);
        Assert.NotNull(controller.ViewBag.Error);
    }

    [Fact]
    public async Task DisableTwoFactor_ForAnonymousUser_Forbids()
    {
        var controller = CreateController(CreateOptions());

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DisableTwoFactor_ForResident_Forbids()
    {
        var controller = CreateController(CreateOptions(), "resident");

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task DisableTwoFactor_ForAnAccountWithoutAnAdminAssignment_Forbids()
    {
        var controller = CreateController(CreateOptions(), "admin");

        var result = await controller.DisableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        Assert.IsType<ForbidResult>(result);
    }

    private static string EnrollmentPendingJson(DateTimeOffset? expiresAt = null) =>
        System.Text.Json.JsonSerializer.Serialize(new
        {
            Result = new AuthResult
            {
                Uid = Guid.NewGuid().ToString("D"),
                Role = "admin",
                Name = "Admin",
                Email = "admin@example.test",
                UsesTargetIdentity = true
            },
            ExpiresAt = expiresAt ?? DateTimeOffset.UtcNow.AddMinutes(5),
            RequiresEnrollment = true
        });

    [Fact]
    public async Task TwoFactorSetup_WithAnExpiredEnrollmentSession_RedirectsToTheLogin()
    {
        var controller = CreateController(CreateOptions());
        controller.HttpContext.Session.SetString("2fa_pending", EnrollmentPendingJson());

        var result = await controller.TwoFactorSetup();

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task EnableTwoFactor_WithAnExpiredEnrollmentSession_RedirectsToTheLogin()
    {
        var controller = CreateController(CreateOptions());
        controller.HttpContext.Session.SetString("2fa_pending", EnrollmentPendingJson());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
    }

    [Fact]
    public async Task EnableTwoFactor_WithAStaleRoleContext_RedirectsToTheLogin()
    {
        var controller = CreateController(CreateOptions());
        controller.HttpContext.Session.SetString("2fa_pending", EnrollmentPendingJson());
        controller.HttpContext.Session.SetString("2fa_setup_secret", "JBSWY3DPEHPK3PXP");
        controller.HttpContext.Session.SetString("2fa_setup_expires",
            DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds().ToString());

        var result = await controller.EnableTwoFactor(new TwoFactorVerifyVm { Code = "123456" });

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.Null(controller.HttpContext.Session.GetString("2fa_pending"));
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
