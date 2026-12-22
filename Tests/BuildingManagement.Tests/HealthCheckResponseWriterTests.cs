using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using System.Text;
using System.Text.Json;

namespace BuildingManagement.Tests;

public class HealthCheckResponseWriterTests
{
    private static HealthReport Report(params (string Name, HealthStatus Status, Exception? Error)[] entries)
    {
        var dictionary = entries.ToDictionary(
            entry => entry.Name,
            entry => new HealthReportEntry(
                entry.Status, description: null, TimeSpan.FromMilliseconds(5), entry.Error, data: null));
        return new HealthReport(dictionary, TimeSpan.FromMilliseconds(12));
    }

    private static async Task<string> WriteAsync(HealthReport report, HttpContext context)
    {
        await HealthCheckResponseWriter.WriteAsync(context, report);
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    private static DefaultHttpContext Context()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    [Fact]
    public async Task WriteAsync_SerializesTheStatusAndChecks()
    {
        var context = Context();

        var json = await WriteAsync(Report(
            ("Database", HealthStatus.Healthy, null),
            ("Disk", HealthStatus.Degraded, null)), context);

        Assert.StartsWith("application/json", context.Response.ContentType);
        using var document = JsonDocument.Parse(json);
        Assert.Equal("Degraded", document.RootElement.GetProperty("status").GetString());
        var checks = document.RootElement.GetProperty("checks").EnumerateArray().ToList();
        Assert.Equal(2, checks.Count);
        Assert.Contains(checks, check => check.GetProperty("name").GetString() == "Database" &&
                                         check.GetProperty("status").GetString() == "Healthy");
        Assert.Contains(checks, check => check.GetProperty("name").GetString() == "Disk" &&
                                         check.GetProperty("status").GetString() == "Degraded");
    }

    [Fact]
    public async Task WriteAsync_DoesNotLeakExceptionDetails()
    {
        var context = Context();

        var json = await WriteAsync(Report(
            ("Database", HealthStatus.Unhealthy,
                new InvalidOperationException("secret connection string password=123"))), context);

        using var document = JsonDocument.Parse(json);
        Assert.Equal("Unhealthy", document.RootElement.GetProperty("status").GetString());
        Assert.DoesNotContain("secret connection string", json);
        Assert.DoesNotContain("password", json);
        Assert.DoesNotContain("exception", json, StringComparison.OrdinalIgnoreCase);
    }
}
