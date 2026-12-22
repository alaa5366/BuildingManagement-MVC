using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

public sealed class AccountControllerMfaTests
{
    [Fact]
    public async Task VerifyTwoFactor_Get_RedirectsToTheUnifiedLogin()
    {
        var controller = CreateController();

        var result = await Task.FromResult(controller.VerifyTwoFactor());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
    }

    [Fact]
    public async Task CancelTwoFactor_ClearsPendingStateAndRedirects()
    {
        var controller = CreateController();
        var session = controller.HttpContext.Session;
        session.SetString("2fa_pending", "{}");
        session.SetString("2fa_setup_secret", "secret");
        session.SetString("2fa_setup_expires", "expiry");

        var result = await Task.FromResult(controller.CancelTwoFactor());

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AccountController.UnifiedLogin), redirect.ActionName);
        Assert.False(session.Keys.Any());
    }

    [Fact]
    public async Task TwoFactorSettings_ForAnAnonymousUser_Challenges()
    {
        var result = await Task.FromResult(CreateController().TwoFactorSettings());

        Assert.IsType<ChallengeResult>(result);
    }

    [Fact]
    public async Task TwoFactorSettings_ForANonAdminRole_Forbids()
    {
        var result = await Task.FromResult(CreateController("resident").TwoFactorSettings());

        Assert.IsType<ForbidResult>(result);
    }

    [Fact]
    public async Task TwoFactorSettings_ForAnImpersonatedAdmin_Forbids()
    {
        var controller = CreateController("admin", impersonated: true);

        var result = await Task.FromResult(controller.TwoFactorSettings());

        Assert.IsType<ForbidResult>(result);
    }

    private static AccountController CreateController(string? role = null, bool impersonated = false)
    {
        var controller = new AccountController(
            identityAuth: null!,
            buildings: null!,
            throttle: null!,
            twoFactor: null!,
            qrGenerator: null!,
            targetQr: null!,
            settings: null!,
            roleContexts: null!,
            logger: NullLogger<AccountController>.Instance);

        var claims = new List<Claim>();
        if (role is not null)
        {
            claims.Add(new Claim(ClaimTypes.Role, role));
            claims.Add(new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString("D")));
        }
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims,
                authenticationType: role is null ? null : "TestAuth"))
        };
        httpContext.Features.Set<ISessionFeature>(new SessionFeature { Session = new TestSession() });
        controller.ControllerContext = new ControllerContext { HttpContext = httpContext };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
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
