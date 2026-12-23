namespace BuildingManagementMvc.Services;

/// <summary>Outcome of an apartment lifecycle operation.</summary>
public enum ApartmentLifecycleOutcome
{
    /// <summary>The building or apartment was not found.</summary>
    NotFound,
    /// <summary>The apartment is already open.</summary>
    AlreadyOpen,
    /// <summary>The apartment is already closed.</summary>
    AlreadyClosed,
    /// <summary>The apartment is already disabled.</summary>
    AlreadyDisabled,
    /// <summary>The apartment is already enabled.</summary>
    AlreadyEnabled,
    /// <summary>The apartment was opened.</summary>
    Opened,
    /// <summary>The apartment was closed.</summary>
    Closed,
    /// <summary>The apartment was disabled.</summary>
    Disabled,
    /// <summary>The apartment was enabled.</summary>
    Enabled
}

/// <summary>Result of an apartment lifecycle operation.</summary>
/// <param name="Outcome">What happened.</param>
/// <param name="ApartmentNumber">The apartment number when it was resolved.</param>
public sealed record ApartmentLifecycleResult(ApartmentLifecycleOutcome Outcome, int ApartmentNumber = 0);

/// <summary>
/// Opens, closes, disables and enables apartments. It updates the building document,
/// recalculates the wallet distribution when an apartment closes, notifies the
/// resident and writes the audit entry, leaving controllers with message and
/// redirect handling only.
/// </summary>
public sealed class ApartmentLifecycleService
{
    private readonly BuildingsService _buildings;
    private readonly WalletService _wallet;
    private readonly TargetNotificationsService _notifications;
    private readonly IAuditLogger _audit;
    private readonly ILogger<ApartmentLifecycleService> _logger;

    /// <summary>Initializes a new instance of the <see cref="ApartmentLifecycleService"/> class.</summary>
    public ApartmentLifecycleService(
        BuildingsService buildings,
        WalletService wallet,
        TargetNotificationsService notifications,
        IAuditLogger audit,
        ILogger<ApartmentLifecycleService> logger)
    {
        _buildings = buildings;
        _wallet = wallet;
        _notifications = notifications;
        _audit = audit;
        _logger = logger;
    }

    /// <summary>Reopens a closed apartment.</summary>
    public async Task<ApartmentLifecycleResult> OpenAsync(
        string buildingId, string apartmentId, string actorUserId, CancellationToken cancellationToken = default)
    {
        var (building, apt) = await ResolveAsync(buildingId, apartmentId);
        if (building == null || apt == null) return new(ApartmentLifecycleOutcome.NotFound);

        if (!apt.Closed)
            return new(ApartmentLifecycleOutcome.AlreadyOpen, apt.Number);

        apt.Closed = false;
        apt.OpenDate = DateTime.UtcNow.ToString("o");
        apt.CloseDate = null;

        await _buildings.SaveFullAsync(building);
        await NotifyResidentAsync(buildingId, apt.Id, "تم إعادة تفعيل شقتك",
            $"تم إعادة تفعيل شقتك رقم {apt.Number} في {building.Name}.",
            "apartment_reopened", "🔓", cancellationToken);

        await _audit.LogAsync(
            action: "apartment.opened",
            buildingId: building.Id,
            apartmentId: apt.Id,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.Number, aptOwner = apt.Owner },
            severity: "warning");

        return new(ApartmentLifecycleOutcome.Opened, apt.Number);
    }

    /// <summary>Closes an open apartment and recalculates the current wallet distribution.</summary>
    public async Task<ApartmentLifecycleResult> CloseAsync(
        string buildingId, string apartmentId, string? reason, string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var (building, apt) = await ResolveAsync(buildingId, apartmentId);
        if (building == null || apt == null) return new(ApartmentLifecycleOutcome.NotFound);

        if (apt.Closed)
            return new(ApartmentLifecycleOutcome.AlreadyClosed, apt.Number);

        apt.Closed = true;
        apt.CloseDate = DateTime.UtcNow.ToString("o");

        if (!string.IsNullOrWhiteSpace(reason))
        {
            apt.Notes = string.IsNullOrWhiteSpace(apt.Notes)
                ? reason
                : $"{apt.Notes}\n{reason}";
        }

        var currentMonth = WalletService.CurrentMonthKey();
        _wallet.RecalculateDistribution(building, currentMonth);
        _wallet.RecalculateRevenueDistribution(building, currentMonth);

        await _buildings.SaveFullAsync(building);
        await NotifyResidentAsync(buildingId, apt.Id, "تم إغلاق شقتك",
            $"تم إغلاق شقتك رقم {apt.Number} في {building.Name}. {reason}".Trim(),
            "apartment_closed", "🔒", cancellationToken);

        await _audit.LogAsync(
            action: "apartment.closed",
            buildingId: building.Id,
            apartmentId: apt.Id,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.Number, aptOwner = apt.Owner, reason = reason ?? "" },
            severity: "warning");

        return new(ApartmentLifecycleOutcome.Closed, apt.Number);
    }

    /// <summary>Disables an apartment with an optional reason.</summary>
    public async Task<ApartmentLifecycleResult> DisableAsync(
        string buildingId, string apartmentId, string? reason, string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var (building, apt) = await ResolveAsync(buildingId, apartmentId);
        if (building == null || apt == null) return new(ApartmentLifecycleOutcome.NotFound);

        if (apt.Disabled)
            return new(ApartmentLifecycleOutcome.AlreadyDisabled, apt.Number);

        apt.Disabled = true;
        apt.DisabledReason = reason ?? "";

        await _buildings.SaveFullAsync(building);
        await NotifyResidentAsync(buildingId, apt.Id, "تم تعطيل حساب الشقة",
            $"تم تعطيل الشقة رقم {apt.Number} في {building.Name}. {reason}".Trim(),
            "apartment_disabled", "🚫", cancellationToken);

        await _audit.LogAsync(
            action: "apartment.disabled",
            buildingId: building.Id,
            apartmentId: apt.Id,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.Number, aptOwner = apt.Owner, reason = reason ?? "" },
            severity: "warning");

        return new(ApartmentLifecycleOutcome.Disabled, apt.Number);
    }

    /// <summary>Re-enables a disabled apartment.</summary>
    public async Task<ApartmentLifecycleResult> EnableAsync(
        string buildingId, string apartmentId, string? reason, string actorUserId,
        CancellationToken cancellationToken = default)
    {
        var (building, apt) = await ResolveAsync(buildingId, apartmentId);
        if (building == null || apt == null) return new(ApartmentLifecycleOutcome.NotFound);

        if (!apt.Disabled)
            return new(ApartmentLifecycleOutcome.AlreadyEnabled, apt.Number);

        apt.Disabled = false;
        apt.DisabledReason = "";

        await _buildings.SaveFullAsync(building);
        await NotifyResidentAsync(buildingId, apt.Id, "تم إعادة تفعيل حساب الشقة",
            $"تم إعادة تفعيل الشقة رقم {apt.Number} في {building.Name}. {reason}".Trim(),
            "apartment_enabled", "✅", cancellationToken);

        await _audit.LogAsync(
            action: "apartment.enabled",
            buildingId: building.Id,
            apartmentId: apt.Id,
            userId: actorUserId,
            userRole: "admin",
            metadata: new { aptNumber = apt.Number, aptOwner = apt.Owner, reason = reason ?? "" },
            severity: "info");

        return new(ApartmentLifecycleOutcome.Enabled, apt.Number);
    }

    private async Task<(Models.Building? Building, Models.Apartment? Apartment)> ResolveAsync(
        string buildingId, string apartmentId)
    {
        var building = await _buildings.GetByIdAsync(buildingId);
        if (building == null) return (null, null);
        return (building, building.Apartments.FirstOrDefault(a => a.Id == apartmentId));
    }

    private async Task NotifyResidentAsync(
        string buildingId, string apartmentId, string title, string body,
        string type, string icon, CancellationToken cancellationToken)
    {
        try
        {
            await _notifications.CreateResidentDepositNoticeAsync(
                buildingId, apartmentId, title, body, cancellationToken, type, icon);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Apartment notification failed for building {BuildingId}, apartment {ApartmentId}.",
                buildingId, apartmentId);
        }
    }
}
