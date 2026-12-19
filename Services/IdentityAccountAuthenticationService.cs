using System.Data;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BuildingManagementMvc.Services;

/// <summary>Authenticates resident, admin, and allow-listed SuperAdmin accounts against target identity tables.</summary>
public sealed partial class IdentityAccountAuthenticationService
{
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly IPasswordHasher _hasher;
    private readonly ILogger<IdentityAccountAuthenticationService>? _logger;

    public IdentityAccountAuthenticationService(
        IDbContextFactory<AppDbContext> dbFactory,
        IPasswordHasher hasher,
        ILogger<IdentityAccountAuthenticationService>? logger = null)
    {
        _dbFactory = dbFactory;
        _hasher = hasher;
        _logger = logger;
    }

    /// <summary>
    /// Records the last successful sign-in without the optimistic-concurrency round trip.
    /// One sign-in may run several authenticators (resident, admin, tenant) that update the
    /// same account row in parallel, and a RowVersion conflict must never reject otherwise
    /// valid credentials. Last-login tracking is best-effort telemetry.
    /// </summary>
    private static async Task SaveLastLoginAsync(
        AppDbContext db, Guid accountId, DateTime now, CancellationToken cancellationToken)
    {
        try
        {
            await db.UserAccounts
                .Where(item => item.AccountId == accountId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(item => item.LastLoginAtUtc, now),
                    cancellationToken);
        }
        catch (Exception ex) when (ex is DbUpdateException or InvalidOperationException)
        {
            // Best effort only; sign-in continues with the already validated identity.
        }
    }
}
