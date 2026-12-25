using System.Text.Json;
using BuildingManagementMvc.Startup;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>
/// Regression coverage for <see cref="AuthenticationSetup"/>: the cookie/session/antiforgery
/// option values and the redirect events that turn unauthenticated API calls into problem+json
/// responses instead of HTML redirects.
/// </summary>
public sealed class StartupAuthenticationSetupCoverageS25
{
    private static WebApplication CreateApp(
        CookieSecurePolicy securePolicy = CookieSecurePolicy.SameAsRequest,
        Action<IServiceCollection>? configure = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddDistributedMemoryCache();
        configure?.Invoke(builder.Services);
        AuthenticationSetup.AddCookieAuthentication(builder, securePolicy);
        AuthenticationSetup.AddSessionTempDataAndAntiforgery(builder, securePolicy);
        return builder.Build();
    }

    private static CookieAuthenticationOptions CookieOptions(WebApplication app) =>
        app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);

    private static DefaultHttpContext CreateHttpContext(
        IServiceProvider requestServices, string path, string? accept = null, bool xmlHttpRequest = false)
    {
        var context = new DefaultHttpContext { RequestServices = requestServices };
        context.Request.Path = path;
        if (accept != null) context.Request.Headers.Accept = accept;
        if (xmlHttpRequest) context.Request.Headers["X-Requested-With"] = "XMLHttpRequest";
        context.Response.Body = new MemoryStream();
        return context;
    }

    private static RedirectContext<CookieAuthenticationOptions> RedirectContext(
        DefaultHttpContext context, CookieAuthenticationOptions options, string redirectUri)
    {
        var scheme = new AuthenticationScheme(
            CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        return new RedirectContext<CookieAuthenticationOptions>(
            context, scheme, options, new AuthenticationProperties(), redirectUri);
    }

    private static async Task<JsonElement> ReadJsonAsync(HttpResponse response)
    {
        response.Body.Position = 0;
        using var document = await JsonDocument.ParseAsync(response.Body);
        return document.RootElement.Clone();
    }

    [Theory]
    [InlineData(CookieSecurePolicy.SameAsRequest)]
    [InlineData(CookieSecurePolicy.Always)]
    public void AddCookieAuthentication_ConfiguresCookieAndRedirectOptions(CookieSecurePolicy securePolicy)
    {
        using var app = CreateApp(securePolicy);

        var options = CookieOptions(app);

        Assert.Equal("/Account/LoginChoice", options.LoginPath);
        Assert.Equal("/Home/AccessDenied", options.AccessDeniedPath);
        Assert.Equal(TimeSpan.FromDays(7), options.ExpireTimeSpan);
        Assert.True(options.SlidingExpiration);
        Assert.Equal("bm_auth", options.Cookie.Name);
        Assert.True(options.Cookie.HttpOnly);
        Assert.Equal(securePolicy, options.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Lax, options.Cookie.SameSite);
        Assert.NotNull(options.Events);
    }

    [Fact]
    public void AddCookieAuthentication_RegistersAuthorizationServices()
    {
        using var app = CreateApp();
        using var requestScope = app.Services.CreateScope();

        Assert.NotNull(app.Services.GetService<IAuthorizationService>());
    }

    [Theory]
    [InlineData(CookieSecurePolicy.SameAsRequest)]
    [InlineData(CookieSecurePolicy.Always)]
    public void AddSessionTempDataAndAntiforgery_ConfiguresCookies(CookieSecurePolicy securePolicy)
    {
        using var app = CreateApp(securePolicy);

        var session = app.Services.GetRequiredService<IOptions<SessionOptions>>().Value;
        Assert.Equal(TimeSpan.FromMinutes(30), session.IdleTimeout);
        Assert.True(session.Cookie.HttpOnly);
        Assert.True(session.Cookie.IsEssential);
        Assert.Equal("bm_session", session.Cookie.Name);
        Assert.Equal(securePolicy, session.Cookie.SecurePolicy);

        var tempData = app.Services.GetRequiredService<IOptions<CookieTempDataProviderOptions>>().Value;
        Assert.Equal("bm_tempdata", tempData.Cookie.Name);
        Assert.True(tempData.Cookie.HttpOnly);
        Assert.Equal(securePolicy, tempData.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Lax, tempData.Cookie.SameSite);

        var antiforgery = app.Services.GetRequiredService<IOptions<AntiforgeryOptions>>().Value;
        Assert.True(antiforgery.Cookie.HttpOnly);
        Assert.Equal(securePolicy, antiforgery.Cookie.SecurePolicy);
        Assert.Equal(SameSiteMode.Lax, antiforgery.Cookie.SameSite);
    }

    [Theory]
    [InlineData("/api/buildings", null, false)]
    [InlineData("/dashboard", null, true)]
    [InlineData("/dashboard", "application/json", false)]
    [InlineData("/dashboard", "text/html,application/json", true)]
    public async Task OnRedirectToLogin_ReturnsProblemJsonForNonBrowserRequests(
        string path, string? accept, bool expectRedirect)
    {
        using var app = CreateApp();
        using var requestScope = app.Services.CreateScope();
        var options = CookieOptions(app);
        var context = CreateHttpContext(requestScope.ServiceProvider, path, accept);
        var redirect = RedirectContext(context, options, "/Account/LoginChoice?returnUrl=%2Fdashboard");

        await options.Events.OnRedirectToLogin(redirect);

        if (expectRedirect)
        {
            Assert.Equal(StatusCodes.Status302Found, context.Response.StatusCode);
            Assert.Equal("/Account/LoginChoice?returnUrl=%2Fdashboard", context.Response.Headers.Location);
            return;
        }

        Assert.Equal(StatusCodes.Status401Unauthorized, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        var json = await ReadJsonAsync(context.Response);
        Assert.Equal("about:blank", json.GetProperty("type").GetString());
        Assert.Equal("Authentication required", json.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status401Unauthorized, json.GetProperty("status").GetInt32());
        Assert.Equal(context.TraceIdentifier, json.GetProperty("traceId").GetString());
    }

    [Fact]
    public async Task OnRedirectToAccessDenied_ReturnsProblemJsonForApiRequest()
    {
        using var app = CreateApp();
        using var requestScope = app.Services.CreateScope();
        var options = CookieOptions(app);
        var context = CreateHttpContext(requestScope.ServiceProvider, "/api/wallet", xmlHttpRequest: true);
        var redirect = RedirectContext(context, options, "/Home/AccessDenied");

        await options.Events.OnRedirectToAccessDenied(redirect);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
        Assert.Equal("application/problem+json", context.Response.ContentType);
        var json = await ReadJsonAsync(context.Response);
        Assert.Equal("about:blank", json.GetProperty("type").GetString());
        Assert.Equal("Access denied", json.GetProperty("title").GetString());
        Assert.Equal(StatusCodes.Status403Forbidden, json.GetProperty("status").GetInt32());
        Assert.Equal(context.TraceIdentifier, json.GetProperty("traceId").GetString());
    }

    [Theory]
    [InlineData(null, "/Home/AccessDenied?reason=PermissionDenied")]
    [InlineData("SubscriptionExpired", "/Home/AccessDenied?reason=SubscriptionExpired")]
    public async Task OnRedirectToAccessDenied_RedirectsBrowserRequestsWithReason(
        string? reason, string expectedLocation)
    {
        using var app = CreateApp();
        using var requestScope = app.Services.CreateScope();
        var options = CookieOptions(app);
        var context = CreateHttpContext(requestScope.ServiceProvider, "/dashboard", accept: "text/html");
        if (reason != null) context.Items["AccessDeniedReason"] = reason;

        await options.Events.OnRedirectToAccessDenied(RedirectContext(context, options, "/Home/AccessDenied"));

        Assert.Equal(StatusCodes.Status302Found, context.Response.StatusCode);
        Assert.Equal(expectedLocation, context.Response.Headers.Location);
    }
}
