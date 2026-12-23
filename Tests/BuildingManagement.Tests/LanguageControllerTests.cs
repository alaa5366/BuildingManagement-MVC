using System.Reflection;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers LanguageController: anonymous access, the culture and language
/// cookies it writes, enabled-culture resolution and the local redirect.
/// </summary>
public sealed class LanguageControllerTests
{
    private const string LanguageCookieName = "bm_lang";

    [Fact]
    public void Set_IsAnonymousAndHttpGet()
    {
        Assert.NotEmpty(typeof(LanguageController)
            .GetCustomAttributes<AllowAnonymousAttribute>(inherit: true));

        var action = typeof(LanguageController).GetMethod(nameof(LanguageController.Set));

        Assert.NotNull(action);
        Assert.NotEmpty(action!.GetCustomAttributes<HttpGetAttribute>(inherit: true));
    }

    [Fact]
    public void Set_AppendsTheCultureAndLanguageCookies()
    {
        var (controller, http) = CreateController();

        var result = controller.Set("en", null);

        Assert.IsType<LocalRedirectResult>(result);
        Assert.Equal(2, http.Response.Headers["Set-Cookie"].Count);

        var cultureValue = CookieValue(http, CookieRequestCultureProvider.DefaultCookieName);
        var languageValue = CookieValue(http, LanguageCookieName);
        var parsed = CookieRequestCultureProvider.ParseCookieValue(cultureValue);
        Assert.NotNull(parsed);
        Assert.Equal(languageValue, parsed!.Cultures.Single().Value);
        Assert.Equal(languageValue, parsed.UICultures.Single().Value);

        var cultureHeader = HeaderFor(http, CookieRequestCultureProvider.DefaultCookieName);
        var languageHeader = HeaderFor(http, LanguageCookieName);
        Assert.Contains("samesite=lax", cultureHeader, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=lax", languageHeader, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", cultureHeader, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("expires=", languageHeader, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("httponly", cultureHeader, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("httponly", languageHeader, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cultureHeader, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", languageHeader, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Set_OnHttps_SecuresTheCultureCookieOnly()
    {
        var (controller, http) = CreateController(https: true);

        controller.Set("en", null);

        Assert.Contains("secure",
            HeaderFor(http, CookieRequestCultureProvider.DefaultCookieName),
            StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure",
            HeaderFor(http, LanguageCookieName),
            StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Set_ForAnInvalidCulture_FallsBackToTheDefaultLanguage()
    {
        // ResolveEnabledCulture reads the process-wide runtime cache; refresh it
        // through the same public path the application uses so the catalog is known.
        await SeedLanguageCatalogAsync(
            new LanguageEntity
            {
                CultureCode = "ar", EnglishName = "Arabic", NativeName = "العربية",
                Direction = "rtl", IsEnabled = true, IsDefault = true
            },
            new LanguageEntity
            {
                CultureCode = "en", EnglishName = "English", NativeName = "English",
                Direction = "ltr", IsEnabled = true
            });

        var (controller, http) = CreateController();
        controller.Set("en", null);
        Assert.Equal("en", CookieValue(http, LanguageCookieName));

        (controller, http) = CreateController();
        controller.Set("zz-invalid", null);
        Assert.Equal("ar", CookieValue(http, LanguageCookieName));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Set_WithoutAReturnUrl_RedirectsToTheRoot(string? returnUrl)
    {
        var (controller, _) = CreateController();

        var redirect = Assert.IsType<LocalRedirectResult>(controller.Set("en", returnUrl));

        Assert.Equal("/", redirect.Url);
    }

    [Theory]
    [InlineData("/buildings")]
    [InlineData("/settings/own?tab=2")]
    [InlineData("invoices/1")]
    public void Set_WithAReturnUrl_RedirectsToIt(string returnUrl)
    {
        var (controller, _) = CreateController();

        var redirect = Assert.IsType<LocalRedirectResult>(controller.Set("en", returnUrl));

        Assert.Equal(returnUrl, redirect.Url);
    }

    private static (LanguageController Controller, DefaultHttpContext Http) CreateController(bool https = false)
    {
        var http = new DefaultHttpContext();
        if (https) http.Request.Scheme = "https";
        var controller = new LanguageController
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };
        return (controller, http);
    }

    private static async Task SeedLanguageCatalogAsync(params LanguageEntity[] languages)
    {
        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("language-controller-" + Guid.NewGuid().ToString("N"))
            .Options;
        await using (var db = new AppDbContext(options))
        {
            db.Languages.AddRange(languages);
            await db.SaveChangesAsync();
        }

        var service = new LanguageAdministrationService(
            new TestDbContextFactory(options),
            Mock.Of<IAuditLogger>(),
            NullLogger<LanguageAdministrationService>.Instance);
        await service.RefreshRuntimeAsync();
    }

    private static string HeaderFor(DefaultHttpContext http, string cookieName)
    {
        var headers = http.Response.Headers["Set-Cookie"];
        return Assert.Single(headers.Where(header =>
            header is not null && header.StartsWith(cookieName + "=", StringComparison.Ordinal)))!;
    }

    private static string CookieValue(DefaultHttpContext http, string cookieName)
    {
        var header = HeaderFor(http, cookieName);
        var pair = header.Split(';', 2)[0];
        return Uri.UnescapeDataString(pair[(cookieName.Length + 1)..]);
    }

    private sealed class TestDbContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);

        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default)
            => Task.FromResult(CreateDbContext());
    }
}
