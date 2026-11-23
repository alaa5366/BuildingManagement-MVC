namespace BuildingManagementMvc.Services;

/// <summary>Stable, server-owned feature keys available in commercial subscription plans.</summary>
public static class PlanFeatureCatalog
{
    /// <summary>Describes one supported plan feature.</summary>
    public sealed record Definition(string Key, string Name, string Description, bool SupportsLimit = false);

    /// <summary>All feature definitions supported by the application.</summary>
    public static IReadOnlyList<Definition> All { get; } = new[]
    {
        new Definition("maintenance", "Maintenance requests", "Resident and administrator maintenance workflows."),
        new Definition("polls", "Polls and voting", "Building polls, voting and results."),
        new Definition("wallet", "Resident wallet", "Resident wallet and financial self-service."),
        new Definition("whatsapp", "WhatsApp notifications", "WhatsApp messaging and notification integration."),
        new Definition("qr_access", "QR access", "QR-based resident and visitor access workflows."),
        new Definition("reports", "Advanced reports", "Operational and financial reporting and exports."),
        new Definition("backup", "Backup and restore", "Tenant-scoped backup and restore capabilities."),
        new Definition("audit_logs", "Audit log center", "Advanced audit history and review tools.")
    };

    private static readonly HashSet<string> Keys = All.Select(item => item.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Returns whether a feature key belongs to the server-owned catalog.</summary>
    public static bool IsKnown(string? key) => !string.IsNullOrWhiteSpace(key) && Keys.Contains(key);

    /// <summary>Finds a feature definition by its stable key.</summary>
    public static Definition? Find(string? key) =>
        All.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
}
