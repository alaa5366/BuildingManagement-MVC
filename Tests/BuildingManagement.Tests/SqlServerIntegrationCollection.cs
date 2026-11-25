using Xunit;

namespace BuildingManagement.SqlServerIntegration;

[CollectionDefinition(SqlServerIntegrationCollection.Name, DisableParallelization = true)]
public sealed class SqlServerIntegrationCollection
{
    public const string Name = nameof(SqlServerIntegrationCollection);
}
