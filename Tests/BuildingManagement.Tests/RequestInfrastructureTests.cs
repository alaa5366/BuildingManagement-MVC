using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

public class RequestInfrastructureTests
{
    // ---------------------------------------------------------------
    // CorrelationIdMiddleware
    // ---------------------------------------------------------------
    [Fact]
    public async Task CorrelationMiddleware_GeneratesAnIdForTheRequestAndResponse()
    {
        var nextCalled = false;
        string? traceIdSeenByNext = null;
        var middleware = new CorrelationIdMiddleware(
            context =>
            {
                nextCalled = true;
                traceIdSeenByNext = context.TraceIdentifier;
                return Task.CompletedTask;
            },
            NullLogger<CorrelationIdMiddleware>.Instance);

        var context = new DefaultHttpContext();
        await middleware.InvokeAsync(context);

        Assert.True(nextCalled);
        Assert.Matches("^[0-9a-f]{32}$", context.TraceIdentifier);
        Assert.Equal(context.TraceIdentifier, traceIdSeenByNext);
        Assert.Equal(context.TraceIdentifier, context.Response.Headers[CorrelationIdMiddleware.ResponseHeaderName].ToString());
    }

    [Fact]
    public async Task CorrelationMiddleware_IgnoresClientSuppliedIds()
    {
        var middleware = new CorrelationIdMiddleware(
            _ => Task.CompletedTask,
            NullLogger<CorrelationIdMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Request.Headers[CorrelationIdMiddleware.ResponseHeaderName] = "client-supplied";
        await middleware.InvokeAsync(context);

        Assert.NotEqual("client-supplied", context.TraceIdentifier);
        Assert.NotEqual("client-supplied", context.Response.Headers[CorrelationIdMiddleware.ResponseHeaderName].ToString());
    }

    // ---------------------------------------------------------------
    // HMAC
    // ---------------------------------------------------------------
    [Fact]
    public void Hmac_MatchesAnIndependentSha256Vector()
    {
        // Computed independently with node crypto:
        // createHmac("sha256", "secret-key").update("hello world").digest("hex")
        Assert.Equal(
            "095d5a21fe6d0646db223fdf3de6436bb8dfb2fab0b51677ecf6441fcf5f2a67",
            HMAC.Compute("secret-key", "hello world"));
    }

    [Fact]
    public void Hmac_IsDeterministicAndKeyDependent()
    {
        var first = HMAC.Compute("key-a", "payload");
        var second = HMAC.Compute("key-a", "payload");
        var otherKey = HMAC.Compute("key-b", "payload");
        var otherData = HMAC.Compute("key-a", "payload-2");

        Assert.Equal(first, second);
        Assert.NotEqual(first, otherKey);
        Assert.NotEqual(first, otherData);
        Assert.Matches("^[0-9a-f]{64}$", first);
    }
}
