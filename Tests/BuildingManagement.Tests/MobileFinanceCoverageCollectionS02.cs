namespace BuildingManagement.Tests;

/// <summary>
/// Groups the S02 mobile finance coverage tests so they never configure the shared
/// SuperAdmin allow-list at the same time as each other.
/// </summary>
[CollectionDefinition(MobileFinanceCoverageCollectionS02.Name, DisableParallelization = true)]
public sealed class MobileFinanceCoverageCollectionS02
{
    public const string Name = nameof(MobileFinanceCoverageCollectionS02);
}
