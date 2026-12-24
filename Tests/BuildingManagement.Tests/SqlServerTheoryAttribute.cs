using Xunit;

namespace BuildingManagement.SqlServerIntegration;

/// <summary>
/// Runs SQL Server integration theories only against the three explicitly approved local QA databases.
/// Mirrors <see cref="SqlServerFactAttribute"/> so theories don't execute (and fail) in no-SQL CI jobs.
/// </summary>
public sealed class SqlServerTheoryAttribute : TheoryAttribute
{
    /// <summary>Skips the theory when no approved SQL Server test connection is configured.</summary>
    public SqlServerTheoryAttribute()
    {
        var fact = new SqlServerFactAttribute();
        Skip = fact.Skip;
    }
}
