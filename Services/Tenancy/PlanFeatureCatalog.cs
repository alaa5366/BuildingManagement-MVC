namespace BuildingManagementMvc.Services;

/// <summary>Stable, server-owned feature keys available in commercial subscription plans.</summary>
public static class PlanFeatureCatalog
{
    /// <summary>Describes one supported plan feature.</summary>
    public sealed record Definition(string Key, string Name, string Description, bool SupportsLimit = false);

    /// <summary>All feature definitions supported by the application.</summary>
    public static IReadOnlyList<Definition> All { get; } = new[]
    {
        new Definition("building_management", "Buildings and apartments", "Building, floor, apartment and occupancy administration."),
        new Definition("resident_management", "Resident management", "Resident records, account provisioning and apartment assignments."),
        new Definition("building_settings", "Building settings", "Building-specific operational, financial and workflow configuration."),
        new Definition("maintenance", "Maintenance requests", "Resident and administrator maintenance workflows."),
        new Definition("polls", "Polls and voting", "Building polls, voting and results."),
        new Definition("wallet", "Resident wallet", "Resident wallet, deposits and financial self-service."),
        new Definition("expenses", "Expense management", "Building expenses and recurring cost records."),
        new Definition("revenues", "Revenue management", "Building revenue and collection records."),
        new Definition("financial_categories", "Financial categories", "Expense and revenue categories and configuration."),
        new Definition("invoices", "Invoices", "Resident and building invoice generation and downloads."),
        new Definition("whatsapp", "WhatsApp notifications", "WhatsApp messaging and notification integration."),
        new Definition("notifications", "In-app notifications", "Resident and administrator notification center."),
        new Definition("qr_access", "QR access", "QR-based resident and visitor access workflows."),
        new Definition("dvr_cctv", "DVR and CCTV cameras", "DVR device management, camera configuration and live video streaming."),
        new Definition("presence", "Presence and activity", "Authenticated user presence and activity status."),
        new Definition("reports", "Advanced reports", "Operational and financial reporting and exports."),
        new Definition("audit_logs", "Audit log center", "Tenant-scoped business audit history and review tools.")
    };

    private static readonly HashSet<string> Keys = All.Select(item => item.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Returns whether a feature key belongs to the server-owned catalog.</summary>
    public static bool IsKnown(string? key) => !string.IsNullOrWhiteSpace(key) && Keys.Contains(key);

    /// <summary>Finds a feature definition by its stable key.</summary>
    public static Definition? Find(string? key) =>
        All.FirstOrDefault(item => string.Equals(item.Key, key, StringComparison.Ordinal));
}
