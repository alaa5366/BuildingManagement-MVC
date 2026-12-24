using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Loads the database-backed localization cache after the host has been built.
/// Keeping this work in host startup allows WebApplicationFactory and EF tooling
/// to intercept the application host before runtime initialization begins.
/// </summary>
public sealed class LanguageRuntimeRefreshHostedService : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public LanguageRuntimeRefreshHostedService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    /// <summary>Loads the runtime localization cache when the host starts.</summary>
    /// <param name="cancellationToken">Token used to cancel host startup.</param>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var languageAdministration = scope.ServiceProvider
            .GetRequiredService<LanguageAdministrationService>();

        await languageAdministration.RefreshRuntimeAsync(cancellationToken);
    }

    /// <summary>Completes shutdown; this service holds no resources after startup.</summary>
    /// <param name="cancellationToken">Token used to cancel host shutdown.</param>
    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
