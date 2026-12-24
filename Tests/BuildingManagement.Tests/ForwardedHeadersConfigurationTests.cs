using BuildingManagementMvc.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the fail-closed forwarded-header configuration (PR11) and its interaction with IIS
/// in-process hosting, where ANCM supplies the request scheme without trusted-proxy headers.
/// </summary>
public sealed class ForwardedHeadersConfigurationTests
{
    [Fact]
    public void Without_known_proxies_forwarded_headers_are_disabled()
    {
        var builder = WebApplication.CreateBuilder();

        HostingSetup.ConfigureForwardedHeaders(builder);

        var options = builder.Services.BuildServiceProvider()
            .GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        Assert.Equal(ForwardedHeaders.None, options.ForwardedHeaders);
        Assert.Empty(options.KnownProxies);
        Assert.Empty(options.KnownIPNetworks);
    }

    [Fact]
    public void With_known_proxies_only_configured_addresses_are_trusted()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Proxy:KnownProxies"] = "10.0.0.5; 192.168.1.10";

        HostingSetup.ConfigureForwardedHeaders(builder);

        var options = builder.Services.BuildServiceProvider()
            .GetRequiredService<IOptions<ForwardedHeadersOptions>>().Value;
        Assert.Equal(
            ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost,
            options.ForwardedHeaders);
        Assert.Equal(2, options.KnownProxies.Count);
        Assert.Contains(System.Net.IPAddress.Parse("10.0.0.5"), options.KnownProxies);
        Assert.Contains(System.Net.IPAddress.Parse("192.168.1.10"), options.KnownProxies);
    }

    [Fact]
    public void Invalid_known_proxy_fails_closed_at_startup()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration["Proxy:KnownProxies"] = "not-an-ip";

        var error = Assert.Throws<InvalidOperationException>(() => HostingSetup.ConfigureForwardedHeaders(builder));
        Assert.Contains("Proxy:KnownProxies", error.Message);
    }
}
