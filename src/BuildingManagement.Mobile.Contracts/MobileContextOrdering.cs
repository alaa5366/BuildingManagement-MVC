namespace BuildingManagement.Mobile.Contracts;

/// <summary>
/// Deterministic ordering for the workspace chooser: contexts of one building are
/// grouped together, its apartments first (by number), then the building admin,
/// then tenant and platform workspaces.
/// </summary>
public static class MobileContextOrdering
{
    public static IReadOnlyList<MobileContextDto> Order(IEnumerable<MobileContextDto> contexts) =>
        contexts
            .OrderBy(context => string.IsNullOrWhiteSpace(context.BuildingId) ? 1 : 0)
            .ThenBy(context => context.BuildingName ?? context.BuildingNumber ?? context.BuildingId ?? "",
                StringComparer.Ordinal)
            .ThenBy(context => RoleRank(context.Role))
            .ThenBy(context => context.ApartmentNumber ?? int.MaxValue)
            .ToList();

    public static int RoleRank(string? role) => role?.ToLowerInvariant() switch
    {
        "resident" => 0,
        "admin" or "building-admin" => 1,
        "tenantbilling" => 2,
        "superadmin" => 3,
        _ => 4
    };
}
