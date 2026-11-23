using Microsoft.Data.SqlClient;
using Xunit;

namespace BuildingManagement.SqlServerIntegration;

/// <summary>Runs SQL Server integration tests only against the three explicitly approved local QA databases.</summary>
public sealed class SqlServerFactAttribute : FactAttribute
{
    private static readonly HashSet<string> AllowedDatabases = new(StringComparer.OrdinalIgnoreCase)
    {
        "BuildingManagement_RestoreTest",
        "BuildingManagement_DeepQA_20261120",
        "BM_QA_MFA_20261121"
    };

    public SqlServerFactAttribute()
    {
        var connectionString = Environment.GetEnvironmentVariable("BM_SQLSERVER_TEST_CONNECTION");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Skip = "Set BM_SQLSERVER_TEST_CONNECTION to one of the approved local QA databases.";
            return;
        }

        try
        {
            var builder = new SqlConnectionStringBuilder(connectionString);
            if (!AllowedDatabases.Contains(builder.InitialCatalog))
                Skip = "SQL Server integration tests are restricted to the three approved local QA databases.";
        }
        catch (ArgumentException)
        {
            Skip = "BM_SQLSERVER_TEST_CONNECTION is not a valid SQL Server connection string.";
        }
    }
}
