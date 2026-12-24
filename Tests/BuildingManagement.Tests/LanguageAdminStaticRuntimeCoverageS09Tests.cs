using System.Reflection;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Localization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the static localization runtime cache readers (<c>GetRuntime</c>,
/// <c>GetFallbackRuntime</c>, <c>GetDefaultRuntime</c>, <c>GetDirection</c>,
/// <c>ResolveEnabledCulture</c> and <c>ResolveEnabledRequestCulture</c>), including
/// fallback chains, cycle guards and parent-culture walking.
/// </summary>
/// <remarks>
/// The cache is process-wide, so each scenario installs its fields while holding the
/// service's own cache lock and restores the originals afterwards. That keeps these
/// tests deterministic and prevents them from leaking state into other test classes.
/// </remarks>
[Collection("Language administration runtime S09")]
public sealed class LanguageAdminStaticRuntimeCoverageS09Tests
{
    private const BindingFlags StaticNonPublic = BindingFlags.NonPublic | BindingFlags.Static;

    [Fact]
    public void GetRuntime_FindsDirectValuesAndWalksParentCultures()
    {
        var runtime = Runtime(("fr", [("Greeting_Key", "Bonjour")]));

        WithRuntimeState(runtime, Fallbacks(), Directions(), Enabled(), "ar", () =>
        {
            Assert.Equal("Bonjour", LanguageAdministrationService.GetRuntime("Greeting_Key", "fr"));
            Assert.Equal("Bonjour", LanguageAdministrationService.GetRuntime("Greeting_Key", "fr-CA"));
            Assert.Null(LanguageAdministrationService.GetRuntime("Missing_Key", "fr"));
            Assert.Null(LanguageAdministrationService.GetRuntime("Greeting_Key", "en"));
            Assert.Null(LanguageAdministrationService.GetRuntime("Greeting_Key", "zz-invalid"));
            return true;
        });
    }

    [Fact]
    public void GetFallbackRuntime_FollowsConfiguredFallbacksParentCulturesAndCycles()
    {
        var runtime = Runtime(
            ("ar", [("Configured_Key", "قيمة")]),
            ("en", [("Parent_Key", "English")]));
        var fallbacks = Fallbacks(("fr", "ar-EG"), ("ar", "en"), ("en", "fr"));

        WithRuntimeState(runtime, fallbacks, Directions(), Enabled(), "ar", () =>
        {
            Assert.Equal("قيمة", LanguageAdministrationService.GetFallbackRuntime("Configured_Key", "fr"));
            Assert.Equal("English", LanguageAdministrationService.GetFallbackRuntime("Parent_Key", "fr"));
            Assert.Null(LanguageAdministrationService.GetFallbackRuntime("Cycle_Key", "fr"));
            Assert.Null(LanguageAdministrationService.GetFallbackRuntime("Missing_Key", "fr"));
            Assert.Null(LanguageAdministrationService.GetFallbackRuntime("Configured_Key", "zz-invalid"));
            return true;
        });
        WithRuntimeState(Runtime(), Fallbacks(("fr", "zz-invalid")), Directions(), Enabled(), "ar", () =>
        {
            Assert.Null(LanguageAdministrationService.GetFallbackRuntime("Any_Key", "fr"));
            return true;
        });
    }

    [Fact]
    public void DefaultRuntimeAndCulture_ExposeTheInstalledDefault()
    {
        var runtime = Runtime(("ar", [("Default_Key", "افتراضي")]));

        WithRuntimeState(runtime, Fallbacks(), Directions(), Enabled("ar"), "ar", () =>
        {
            Assert.Equal("ar", LanguageAdministrationService.GetDefaultCulture());
            Assert.Equal("افتراضي", LanguageAdministrationService.GetDefaultRuntime("Default_Key"));
            Assert.Null(LanguageAdministrationService.GetDefaultRuntime("Missing_Key"));
            return true;
        });
    }

    [Fact]
    public void DirectionsAndEnabledLanguages_ResolveParentsAndReturnCopies()
    {
        var directions = Directions(("ar", "RTL"), ("fr", "LTR"));

        WithRuntimeState(Runtime(), Fallbacks(), directions, Enabled("ar", "fr"), "ar", () =>
        {
            Assert.Equal("RTL", LanguageAdministrationService.GetDirection("ar"));
            Assert.Equal("RTL", LanguageAdministrationService.GetDirection("ar-EG"));
            Assert.Equal("LTR", LanguageAdministrationService.GetDirection("fr"));
            Assert.Equal("LTR", LanguageAdministrationService.GetDirection("de"));
            Assert.Equal("LTR", LanguageAdministrationService.GetDirection("zz-invalid"));

            var first = LanguageAdministrationService.GetEnabledLanguages();
            var second = LanguageAdministrationService.GetEnabledLanguages();
            Assert.NotSame(first, second);
            Assert.Equal(new[] { "ar", "fr" }, first.Select(language => language.CultureCode));
            return true;
        });
        Assert.Equal("RTL", WithRuntimeState(() => LanguageAdministrationService.GetDirection("ar-EG")));
    }

    [Fact]
    public void ResolveEnabledRequestCulture_MatchesEnabledCookieCultureOrDefault()
    {
        WithRuntimeState(Runtime(), Fallbacks(), Directions(), Enabled("en", "fr"), "ar", () =>
        {
            Assert.Equal("en", LanguageAdministrationService.ResolveEnabledRequestCulture(
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("en"))));
            Assert.Equal("fr", LanguageAdministrationService.ResolveEnabledRequestCulture(
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("fr"))));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledRequestCulture(
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture("de"))));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledRequestCulture(null));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledRequestCulture("   "));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledRequestCulture("not-a-cookie"));
            return true;
        });
    }

    [Fact]
    public async Task RefreshRuntimeAsync_SwallowsFactoryFailures()
    {
        var factory = new Mock<IDbContextFactory<AppDbContext>>();
        factory.Setup(f => f.CreateDbContextAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("database unavailable"));
        var service = new LanguageAdministrationService(factory.Object, Mock.Of<IAuditLogger>(),
            NullLogger<LanguageAdministrationService>.Instance);

        await service.RefreshRuntimeAsync(CancellationToken.None);
    }

    [Fact]
    public void ResolveEnabledCulture_PrefersRequestedThenDefaultThenFirstEnabled()
    {
        WithRuntimeState(Runtime(), Fallbacks(), Directions(), Enabled("ar", "en"), "ar", () =>
        {
            Assert.Equal("EN", LanguageAdministrationService.ResolveEnabledCulture("EN"));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledCulture(null));
            Assert.Equal("ar", LanguageAdministrationService.ResolveEnabledCulture("de"));
            return true;
        });
        WithRuntimeState(Runtime(), Fallbacks(), Directions(), Enabled("en", "fr"), "ar", () =>
        {
            Assert.Equal("en", LanguageAdministrationService.ResolveEnabledCulture(null));
            return true;
        });
        WithRuntimeState(Runtime(), Fallbacks(), Directions(), Array.Empty<LanguageOptionRow>(), "ar", () =>
        {
            Assert.Equal("en", LanguageAdministrationService.ResolveEnabledCulture("ar"));
            return true;
        });
    }

    private static T WithRuntimeState<T>(Func<T> action) =>
        WithRuntimeState(Runtime(), Fallbacks(), Directions(), Enabled(), "ar", action);

    private static T WithRuntimeState<T>(
        Dictionary<string, Dictionary<string, string>> runtime,
        Dictionary<string, string?> fallbacks,
        Dictionary<string, string> directions,
        IReadOnlyList<LanguageOptionRow> enabled,
        string defaultCulture,
        Func<T> action)
    {
        var type = typeof(LanguageAdministrationService);
        var gate = type.GetField("CacheLock", StaticNonPublic)!.GetValue(null)!;
        var runtimeField = type.GetField("_runtime", StaticNonPublic)!;
        var fallbacksField = type.GetField("_fallbacks", StaticNonPublic)!;
        var directionsField = type.GetField("_directions", StaticNonPublic)!;
        var enabledField = type.GetField("_enabledLanguages", StaticNonPublic)!;
        var defaultField = type.GetField("_defaultCulture", StaticNonPublic)!;
        lock (gate)
        {
            var originals = new[]
            {
                runtimeField.GetValue(null), fallbacksField.GetValue(null), directionsField.GetValue(null),
                enabledField.GetValue(null), defaultField.GetValue(null)
            };
            try
            {
                runtimeField.SetValue(null, runtime);
                fallbacksField.SetValue(null, fallbacks);
                directionsField.SetValue(null, directions);
                enabledField.SetValue(null, enabled);
                defaultField.SetValue(null, defaultCulture);
                return action();
            }
            finally
            {
                runtimeField.SetValue(null, originals[0]);
                fallbacksField.SetValue(null, originals[1]);
                directionsField.SetValue(null, originals[2]);
                enabledField.SetValue(null, originals[3]);
                defaultField.SetValue(null, originals[4]);
            }
        }
    }

    private static Dictionary<string, Dictionary<string, string>> Runtime(
        params (string Culture, (string Key, string Value)[] Values)[] entries) =>
        entries.ToDictionary(entry => entry.Culture,
            entry => entry.Values.ToDictionary(value => value.Key, value => value.Value,
                StringComparer.OrdinalIgnoreCase),
            StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, string?> Fallbacks(params (string Culture, string? Fallback)[] entries) =>
        entries.ToDictionary(entry => entry.Culture, entry => entry.Fallback, StringComparer.OrdinalIgnoreCase);

    private static Dictionary<string, string> Directions(params (string Culture, string Direction)[] entries) =>
        entries.ToDictionary(entry => entry.Culture, entry => entry.Direction, StringComparer.OrdinalIgnoreCase);

    private static LanguageOptionRow[] Enabled(params string[] cultures) =>
        cultures.Select(culture => new LanguageOptionRow(culture, culture, culture, "LTR", null)).ToArray();
}
