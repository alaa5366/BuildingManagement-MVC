using BuildingManagementMvc.Startup;
using BuildingManagementMvc.TagHelpers;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;

namespace BuildingManagement.Tests;

public class SecurityHeadersMiddlewareTests
{
    private static SecurityHeadersMiddleware Create(
        RequestDelegate next, string? cspMode = null, string? allowedImageHosts = null)
    {
        var settings = new Dictionary<string, string?>();
        if (cspMode != null) settings["Security:CspMode"] = cspMode;
        if (allowedImageHosts != null) settings["Security:AllowedImageHosts"] = allowedImageHosts;
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new SecurityHeadersMiddleware(next, configuration);
    }

    [Fact]
    public async Task InvokeAsync_SetsSecurityHeadersAndNonce()
    {
        var called = false;
        var context = new DefaultHttpContext();

        await Create(_ => { called = true; return Task.CompletedTask; }).InvokeAsync(context);

        Assert.True(called);
        Assert.Equal("nosniff", context.Response.Headers["X-Content-Type-Options"]);
        Assert.Equal("SAMEORIGIN", context.Response.Headers["X-Frame-Options"]);
        Assert.Equal("strict-origin-when-cross-origin", context.Response.Headers["Referrer-Policy"]);
        Assert.Equal("same-origin-allow-popups", context.Response.Headers["Cross-Origin-Opener-Policy"]);

        var nonce = Assert.IsType<string>(context.Items[ScriptNonceTagHelper.NonceItemKey]);
        Assert.False(string.IsNullOrEmpty(nonce));

        var policy = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("'nonce-" + nonce + "'", policy);
        Assert.DoesNotContain("unsafe-hashes", policy);
        Assert.Contains("object-src 'none'", policy);
        // Inline <style> elements need the nonce; only style attributes keep unsafe-inline.
        Assert.Contains("style-src-elem 'self' 'nonce-" + nonce + "'", policy);
        Assert.Contains("style-src-attr 'unsafe-inline'", policy);
        Assert.DoesNotContain("style-src 'self' 'unsafe-inline'", policy);
        Assert.Contains("img-src 'self' data: blob: https:;", policy);
    }

    [Fact]
    public async Task InvokeAsync_UsesAFreshNoncePerRequest()
    {
        var first = new DefaultHttpContext();
        var second = new DefaultHttpContext();
        var middleware = Create(_ => Task.CompletedTask);

        await middleware.InvokeAsync(first);
        await middleware.InvokeAsync(second);

        Assert.NotEqual(
            first.Items[ScriptNonceTagHelper.NonceItemKey],
            second.Items[ScriptNonceTagHelper.NonceItemKey]);
    }

    [Fact]
    public async Task InvokeAsync_AllowlistedImageHosts_NarrowImgSrc()
    {
        var context = new DefaultHttpContext();

        await Create(_ => Task.CompletedTask,
            allowedImageHosts: "https://res.cloudinary.com; https://images.example.com")
            .InvokeAsync(context);

        var policy = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("img-src 'self' data: blob: https://res.cloudinary.com https://images.example.com;", policy);
        Assert.DoesNotContain("blob: https:;", policy);
    }

    [Fact]
    public async Task InvokeAsync_InvalidImageHost_IsIgnored()
    {
        var context = new DefaultHttpContext();

        await Create(_ => Task.CompletedTask, allowedImageHosts: "not-a-url,http://insecure.example.com")
            .InvokeAsync(context);

        var policy = context.Response.Headers["Content-Security-Policy"].ToString();
        Assert.Contains("img-src 'self' data: blob: https:;", policy);
    }

    [Fact]
    public async Task InvokeAsync_ReportOnlyMode_UsesReportOnlyHeader()
    {
        var context = new DefaultHttpContext();

        await Create(_ => Task.CompletedTask, "report-only").InvokeAsync(context);

        Assert.False(context.Response.Headers.ContainsKey("Content-Security-Policy"));
        Assert.True(context.Response.Headers.ContainsKey("Content-Security-Policy-Report-Only"));
    }

    [Fact]
    public async Task InvokeAsync_CspOff_DoesNotSetCspHeader()
    {
        var context = new DefaultHttpContext();

        await Create(_ => Task.CompletedTask, "off").InvokeAsync(context);

        Assert.False(context.Response.Headers.ContainsKey("Content-Security-Policy"));
        Assert.False(context.Response.Headers.ContainsKey("Content-Security-Policy-Report-Only"));
        // The nonce is still stored so the tag helper stays consistent.
        Assert.True(context.Items.ContainsKey(ScriptNonceTagHelper.NonceItemKey));
    }

}
