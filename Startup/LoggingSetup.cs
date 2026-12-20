using Serilog;
using Serilog.Events;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// Serilog bootstrap, host integration and request logging.
/// </summary>
public static class LoggingSetup
{
    /// <summary>Creates the bootstrap logger that captures startup failures.</summary>
    public static void CreateBootstrapLogger() =>
        Log.Logger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .WriteTo.Console()
            .CreateBootstrapLogger();

    /// <summary>Integrates Serilog with the host and configures the rolling file sink.</summary>
    public static void Configure(WebApplicationBuilder builder)
    {
        builder.Host.UseSerilog((ctx, services, cfg) =>
        {
            cfg.ReadFrom.Configuration(ctx.Configuration)
               .ReadFrom.Services(services)
               .Enrich.FromLogContext();

            // logs/serilog/ inside the content root (protected by web.config hiddenSegments).
            var logsDir = Path.Combine(ctx.HostingEnvironment.ContentRootPath, "logs", "serilog");
            Directory.CreateDirectory(logsDir);

            cfg.WriteTo.File(
                path: Path.Combine(logsDir, "serilog-.txt"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                rollOnFileSizeLimit: true,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                shared: true,
                outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj} {Properties:j}{NewLine}{Exception}");
        });
    }

    /// <summary>Adds structured request logging with correlation and client diagnostics.</summary>
    public static void UseRequestLogging(WebApplication app)
    {
        app.UseSerilogRequestLogging(options =>
        {
            options.MessageTemplate = "HTTP {RequestMethod} {RequestPath} responded {StatusCode} in {Elapsed:0.0000} ms";
            options.GetLevel = (httpContext, elapsed, ex) =>
            {
                if (ex != null || httpContext.Response.StatusCode >= 500) return LogEventLevel.Error;
                if (httpContext.Response.StatusCode >= 400) return LogEventLevel.Warning;
                return LogEventLevel.Information;
            };
            options.EnrichDiagnosticContext = (diag, ctx) =>
            {
                diag.Set("CorrelationId", ctx.TraceIdentifier);
                diag.Set("RequestHost", ctx.Request.Host.Value ?? "");
                diag.Set("RequestScheme", ctx.Request.Scheme);
                diag.Set("RemoteIp", ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown");
                diag.Set("UserAgent", ctx.Request.Headers.UserAgent.ToString());
            };
        });
    }
}
