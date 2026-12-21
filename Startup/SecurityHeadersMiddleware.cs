using BuildingManagementMvc.TagHelpers;
using System.Security.Cryptography;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Adds baseline security headers and the per-request Content-Security-Policy nonce.
/// The nonce is placed in <see cref="ScriptNonceTagHelper.NonceItemKey"/> for the
/// Razor tag helper; HTML injected at runtime never passes through that helper.
/// </summary>
public sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _cspMode;
    private readonly string _imgSources;

    public SecurityHeadersMiddleware(RequestDelegate next, IConfiguration configuration)
    {
        _next = next;
        _cspMode = (configuration["Security:CspMode"] ?? "enforce").Trim().ToLowerInvariant();

        // Profile photo URLs are free-form by default, so https: stays allowed unless
        // the operator lists explicit image hosts (absolute https URLs).
        var imageHosts = (configuration["Security:AllowedImageHosts"] ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(host => Uri.TryCreate(host, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        _imgSources = imageHosts.Length == 0
            ? "img-src 'self' data: blob: https:; "
            : "img-src 'self' data: blob: " + string.Join(" ", imageHosts) + "; ";
    }

    /// <summary>Writes the headers, stores the nonce and continues the pipeline.</summary>
    public async Task InvokeAsync(HttpContext context)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "SAMEORIGIN";
        headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
        headers["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=()";
        headers["Cross-Origin-Opener-Policy"] = "same-origin-allow-popups";
        headers["X-Permitted-Cross-Domain-Policies"] = "none";
        if (context.Request.Path.StartsWithSegments("/Account") || context.Request.Path.StartsWithSegments("/QrImage"))
        {
            context.Response.OnStarting(() =>
            {
                if (!context.Response.Headers.ContainsKey("Cache-Control"))
                    context.Response.Headers["Cache-Control"] = "no-store";
                return Task.CompletedTask;
            });
        }

        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(18));
        context.Items[ScriptNonceTagHelper.NonceItemKey] = nonce;
        if (_cspMode != "off")
            headers[_cspMode == "report-only" ? "Content-Security-Policy-Report-Only" : "Content-Security-Policy"] = BuildCspPolicy(nonce);

        await _next(context);
    }

    private string BuildCspPolicy(string nonce)
    {
        return "default-src 'self'; " +
            $"script-src 'self' 'nonce-{nonce}'; " +
            "style-src 'self'; " +
            $"style-src-elem 'self' 'nonce-{nonce}'; " +
            "style-src-attr 'unsafe-inline'; " +
            "font-src 'self' data:; " +
            _imgSources +
            "media-src 'self' blob:; " +
            "connect-src 'self'; " +
            "frame-src 'self'; " +
            "worker-src 'self' blob:; " +
            "object-src 'none'; base-uri 'self'; form-action 'self'; frame-ancestors 'self'";
    }
}
