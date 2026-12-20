using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Localization;
using System.Globalization;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Localization services and request-culture resolution.
/// </summary>
public static class LocalizationSetup
{
    /// <summary>Registers localization and the database-backed culture provider.</summary>
    public static void Configure(WebApplicationBuilder builder)
    {
        builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

        builder.Services.Configure<RequestLocalizationOptions>(options =>
        {
            // Enabled languages are selected from the database; register valid .NET cultures so adding a language does not require redeployment.
            var supportedCultures = CultureInfo.GetCultures(CultureTypes.AllCultures)
                .Where(c => !string.IsNullOrWhiteSpace(c.Name))
                .DistinctBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();

            options.DefaultRequestCulture = new RequestCulture(LanguageAdministrationService.GetDefaultCulture());
            options.SupportedCultures = supportedCultures;
            options.SupportedUICultures = supportedCultures;

            options.RequestCultureProviders.Clear();
            options.RequestCultureProviders.Add(new CustomRequestCultureProvider(context =>
            {
                var cookie = context.Request.Cookies[CookieRequestCultureProvider.DefaultCookieName];
                var culture = LanguageAdministrationService.ResolveEnabledRequestCulture(cookie);
                return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(culture));
            }));

            // The database-backed language cache is refreshed before middleware starts,
            // so both the default and cookie validation use the current enabled catalog.
        });
    }
}
