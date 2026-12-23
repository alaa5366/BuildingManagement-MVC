using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;

namespace BuildingManagement.Tests;

/// <summary>
/// Boots the web application in-process (TestServer) for integration tests. It uses the
/// SQL Server database configured through <c>BM_SQLSERVER_TEST_CONNECTION</c> and test-only
/// secrets, and disables the background hosted services.
/// </summary>
public sealed class IntegrationAppFactory : WebApplicationFactory<Program>
{
    /// <summary>The SQL Server connection used by the integration tests, when configured.</summary>
    public static string? ConnectionString => Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");

    /// <inheritdoc />
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Default"] = ConnectionString,
                // Test-only values: the real deployment secrets never belong in tests.
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Excel:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Jwt:SigningKey"] = "0123456789abcdef0123456789abcdef",
                ["Cloudinary:CloudName"] = "test",
                ["Cloudinary:ApiKey"] = "test",
                ["Cloudinary:ApiSecret"] = "test",
                ["Auth:SuperAdminEmails"] = "superadmin@example.invalid",
                ["MobileApi:WebBaseUrl"] = "https://example.test",
                ["DataProtection:KeysPath"] = Path.Combine(Path.GetTempPath(), "bm-integration-keys"),
                ["Backup:Scheduler:Enabled"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Background jobs must not touch the shared test database during a test run.
            foreach (var descriptor in services
                .Where(d => d.ServiceType == typeof(IHostedService))
                .Where(d => d.ImplementationType == typeof(BackupScheduler) ||
                            d.ImplementationType == typeof(TenantSubscriptionLifecycleService))
                .ToList())
            {
                services.Remove(descriptor);
            }

            // Force the application under test onto the same database as the seeder,
            // regardless of any ambient connection string.
            services.RemoveAll<IDbContextFactory<AppDbContext>>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.AddDbContextFactory<AppDbContext>(options =>
                options.UseSqlServer(ConnectionString,
                    sql => sql.UseQuerySplittingBehavior(QuerySplittingBehavior.SplitQuery)));
        });
    }
}
