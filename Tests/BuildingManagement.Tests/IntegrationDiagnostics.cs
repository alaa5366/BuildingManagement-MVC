using BuildingManagementMvc.Data;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>Describes the effective database of a test host when a sign-in assertion fails.</summary>
internal static class IntegrationDiagnostics
{
    internal static async Task<string> DescribeAsync(IntegrationAppFactory factory)
    {
        var configuration = factory.Services.GetRequiredService<IConfiguration>();
        var appConnection = configuration.GetConnectionString("Default") ?? "";
        var seedConnection = IntegrationAppFactory.ConnectionString ?? "";

        static string Describe(string connectionString)
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(connectionString);
                return builder.DataSource + "/" + builder.InitialCatalog;
            }
            catch (ArgumentException)
            {
                return "invalid";
            }
        }

        await using var db = await factory.Services
            .GetRequiredService<IDbContextFactory<AppDbContext>>()
            .CreateDbContextAsync();

        var persons = await db.Persons.CountAsync(person => person.PrimaryPhone == E2EDatabaseSeeder.Phone);
        var accounts = await db.UserAccounts.CountAsync();
        var credentials = await db.UserCredentials.CountAsync();
        var assignments = await db.UserRoleAssignments.CountAsync();

        return $"app={Describe(appConnection)} seed={Describe(seedConnection)} " +
               $"personsWithE2EPhone={persons} accounts={accounts} " +
               $"credentials={credentials} roleAssignments={assignments}";
    }
}
