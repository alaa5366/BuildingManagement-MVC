using OpenTelemetry;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// OpenTelemetry tracing and metrics. The OTLP exporter is enabled only when
/// <c>OpenTelemetry:Endpoint</c> is configured; otherwise the instrumentation
/// stays local and costs nothing.
/// </summary>
public static class ObservabilitySetup
{
    /// <summary>Registers ASP.NET Core and HttpClient instrumentation.</summary>
    public static void Configure(WebApplicationBuilder builder)
    {
        var endpoint = ResolveEndpoint(builder.Configuration["OpenTelemetry:Endpoint"]);
        var serviceName = builder.Configuration["OpenTelemetry:ServiceName"];
        if (string.IsNullOrWhiteSpace(serviceName)) serviceName = "BuildingManagementMVC";

        var otel = builder.Services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName));

        otel.WithTracing(tracing =>
        {
            tracing.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
            if (endpoint != null) tracing.AddOtlpExporter(options => options.Endpoint = endpoint);
        });

        otel.WithMetrics(metrics =>
        {
            metrics.AddAspNetCoreInstrumentation().AddHttpClientInstrumentation();
            if (endpoint != null) metrics.AddOtlpExporter(options => options.Endpoint = endpoint);
        });
    }

    /// <summary>Returns the OTLP endpoint when it is a valid absolute URI, otherwise null.</summary>
    public static Uri? ResolveEndpoint(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) ? uri : null;
}
