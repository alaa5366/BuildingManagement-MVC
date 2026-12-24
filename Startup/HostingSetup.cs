using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using System.Threading.RateLimiting;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Request size limits, rate limiting and forwarded-header trust.
/// </summary>
public static class HostingSetup
{
    /// <summary>Configures form, Kestrel and IIS request limits.</summary>
    public static void ConfigureRequestLimits(WebApplicationBuilder builder)
    {
        builder.Services.Configure<FormOptions>(options =>
        {
            options.ValueCountLimit = 10000;
            options.KeyLengthLimit = 4096;
            options.ValueLengthLimit = 4 * 1024 * 1024;
            options.MultipartBodyLengthLimit = 10 * 1024 * 1024;
            options.MultipartHeadersCountLimit = 32;
            options.MultipartHeadersLengthLimit = 32 * 1024;
        });

        builder.WebHost.ConfigureKestrel(options =>
        {
            options.Limits.MaxRequestHeadersTotalSize = 64 * 1024;
            options.Limits.MaxRequestLineSize = 16 * 1024;
            options.Limits.MaxRequestBodySize = 5 * 1024 * 1024;
            options.Limits.MaxRequestBufferSize = 4 * 1024 * 1024;
        });

        builder.Services.Configure<IISServerOptions>(o => o.MaxRequestBodySize = 5 * 1024 * 1024);
    }

    /// <summary>Registers the named rate-limit policies used by the controllers.</summary>
    public static void AddRateLimiting(WebApplicationBuilder builder)
    {
        builder.Services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

            o.AddPolicy("lookup", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 120,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            o.AddPolicy("login", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 30,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0
                    }));
            o.AddPolicy("mobile-login", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 8,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));
            o.AddPolicy("mobile-refresh", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        AutoReplenishment = true,
                        PermitLimit = 20,
                        Window = TimeSpan.FromMinutes(1),
                        QueueLimit = 0,
                        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
                    }));
            o.AddPolicy("demo-request", httpContext =>
                RateLimitPartition.GetFixedWindowLimiter(
                    httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                    _ => new FixedWindowRateLimiterOptions
                    {
                        PermitLimit = 5,
                        Window = TimeSpan.FromMinutes(15),
                        QueueLimit = 0
                    }));
        });
    }

    /// <summary>Configures trusted proxies for forwarded headers.</summary>
    public static void ConfigureForwardedHeaders(WebApplicationBuilder builder)
    {
        var knownProxies = (builder.Configuration["Proxy:KnownProxies"] ?? "")
            .Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();

            if (knownProxies.Length > 0)
            {
                options.ForwardedHeaders = ForwardedHeaders.XForwardedFor
                                         | ForwardedHeaders.XForwardedProto
                                         | ForwardedHeaders.XForwardedHost;
                foreach (var p in knownProxies)
                    if (System.Net.IPAddress.TryParse(p, out var ip)) options.KnownProxies.Add(ip);
            }
            else
            {
                // Fail closed (PR11): trusting X-Forwarded-Proto from an unconfigured caller lets
                // any client spoof the request scheme. Set Proxy:KnownProxies in production.
                options.ForwardedHeaders = ForwardedHeaders.None;
            }
        });
    }
}
