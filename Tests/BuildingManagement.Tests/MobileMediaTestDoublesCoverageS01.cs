using System.Security.Claims;
using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>In-memory <see cref="IDbContextFactory{TContext}"/> used by the S01 media harness.</summary>
internal sealed class InMemoryDbContextFactoryCoverageS01(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    public AppDbContext CreateDbContext() => new(options);
    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppDbContext(options));
}

/// <summary>Holds the principal that the test authentication handler returns for the next request.</summary>
internal sealed class PrincipalAccessorCoverageS01
{
    public ClaimsPrincipal? Current { get; set; }
}

/// <summary>Test authentication handler that authenticates as the principal held by the accessor.</summary>
internal sealed class PrincipalAuthHandlerCoverageS01(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger,
    System.Text.Encodings.Web.UrlEncoder encoder, PrincipalAccessorCoverageS01 accessor)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var principal = accessor.Current;
        return Task.FromResult(principal is null
            ? AuthenticateResult.NoResult()
            : AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}

/// <summary>HTTP client factory that always returns a client over the supplied stub handler.</summary>
internal sealed class StubHttpClientFactoryCoverageS01(HttpMessageHandler handler) : IHttpClientFactory
{
    public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
}

/// <summary>Records outgoing HTTP requests and answers them with a swappable responder.</summary>
internal sealed class StubHttpMessageHandlerCoverageS01(Func<HttpRequestMessage, HttpResponseMessage> responder)
    : HttpMessageHandler
{
    public Func<HttpRequestMessage, HttpResponseMessage> Responder { get; set; } = responder;
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return Task.FromResult(Responder(request));
    }
}
