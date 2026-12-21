using BuildingManagementMvc.Models;
using System.Text.Json;

namespace BuildingManagementMvc.Services;

/// <summary>Pending role/scope choices stored in the session between sign-in and selection.</summary>
public sealed class PendingRoleContexts
{
    /// <summary>Gets or sets the authenticated contexts.</summary>
    public List<AuthResult> Contexts { get; set; } = new();
    /// <summary>Gets or sets the throttle key of the originating login attempt.</summary>
    public string? ThrottleKey { get; set; }
    /// <summary>Gets or sets the expiry instant.</summary>
    public DateTimeOffset ExpiresAt { get; set; }
}

/// <summary>
/// Keeps the short-lived role/scope selection state in the session and builds the
/// display options shown on the selection page.
/// </summary>
public sealed class RoleContextSelectionService
{
    private const string TokenKey = "role_ctx_token";
    private const string PendingPrefix = "role_ctx_";
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(5);

    private readonly BuildingsService _buildings;

    /// <summary>Initializes a new instance of the <see cref="RoleContextSelectionService"/> class.</summary>
    public RoleContextSelectionService(BuildingsService buildings) => _buildings = buildings;

    /// <summary>Stores the contexts in the session and returns the new session token.</summary>
    public string Start(ISession session, List<AuthResult> contexts, string throttleKey)
    {
        var token = Guid.NewGuid().ToString("N");
        var pending = new PendingRoleContexts
        {
            Contexts = contexts,
            ThrottleKey = throttleKey,
            ExpiresAt = DateTimeOffset.UtcNow.Add(Lifetime)
        };
        session.Clear();
        session.SetString(TokenKey, token);
        session.SetString(PendingPrefix + token, JsonSerializer.Serialize(pending));
        return token;
    }

    /// <summary>
    /// Reads a pending selection, rejecting unknown tokens, expired entries,
    /// malformed JSON and contexts that are not successful target-identity results.
    /// </summary>
    public PendingRoleContexts? Get(ISession session, string token)
    {
        if (!Guid.TryParseExact(token, "N", out _) ||
            !string.Equals(session.GetString(TokenKey), token, StringComparison.Ordinal))
            return null;
        var json = session.GetString(PendingPrefix + token);
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            var pending = JsonSerializer.Deserialize<PendingRoleContexts>(json);
            if (pending == null || pending.ExpiresAt <= DateTimeOffset.UtcNow ||
                pending.Contexts.Count < 2 || pending.Contexts.Any(result =>
                    !result.Success || !result.UsesTargetIdentity || result.Uid == null))
            {
                session.Remove(PendingPrefix + token);
                return null;
            }
            return pending;
        }
        catch (JsonException)
        {
            session.Remove(PendingPrefix + token);
            return null;
        }
    }

    /// <summary>Returns the current selection token, if any.</summary>
    public string GetToken(ISession session) => session.GetString(TokenKey) ?? "";

    /// <summary>Removes one pending selection.</summary>
    public void RemovePending(ISession session, string token) =>
        session.Remove(PendingPrefix + token);

    /// <summary>Removes the current selection token.</summary>
    public void RemoveToken(ISession session) => session.Remove(TokenKey);

    /// <summary>Returns the stable identifier of a context option.</summary>
    public static string GetContextId(AuthResult result) =>
        result.Role == "tenantbilling"
            ? "tenantbilling:" + result.TenantId?.ToString("D")
            : result.Role == "resident"
            ? "resident:" + (result.BuildingIds.FirstOrDefault() ?? "") + ":" + (result.ApartmentId ?? "")
            : result.Role == "admin"
                ? "admin:" + (result.Uid ?? "") + ":" + (result.BuildingIds.FirstOrDefault() ?? "")
                : result.Role ?? "";

    /// <summary>Builds the display options for the selection page.</summary>
    public async Task<List<RoleContextOptionVm>> BuildOptionsAsync(List<AuthResult> contexts)
    {
        var options = new List<RoleContextOptionVm>();
        foreach (var context in contexts)
        {
            if (context.Role == "resident")
            {
                var buildingId = context.BuildingIds.FirstOrDefault() ?? "";
                var building = await _buildings.GetByIdAsync(buildingId);
                var apartment = building?.Apartments.FirstOrDefault(item => item.Id == context.ApartmentId);
                var buildingLabel = building == null
                    ? Loc.T("Building")
                    : $"{building.Name} ({building.BuildingNumber})";
                var apartmentLabel = apartment == null
                    ? context.ApartmentId ?? ""
                    : Loc.T("Apartment_N", apartment.Number);
                options.Add(new RoleContextOptionVm
                {
                    Id = GetContextId(context),
                    Role = "resident",
                    GroupTitle = buildingLabel,
                    Title = apartmentLabel,
                    Description = "دخول الساكن لهذه الشقة",
                    SortNumber = apartment?.Number ?? int.MaxValue
                });
            }
            else if (context.Role == "admin")
            {
                var buildingId = context.BuildingIds.SingleOrDefault();
                if (string.IsNullOrWhiteSpace(buildingId)) continue;
                var building = await _buildings.GetByIdAsync(buildingId);
                var buildingLabel = building == null
                    ? Loc.T("Building")
                    : $"{building.Name} ({building.BuildingNumber})";
                options.Add(new RoleContextOptionVm
                {
                    Id = GetContextId(context),
                    Role = "admin",
                    GroupTitle = buildingLabel,
                    Title = "مدير العمارة",
                    Description = $"إدارة وصلاحيات عمارة {buildingLabel}"
                });
            }
            else if (context.Role == "tenantbilling")
            {
                options.Add(new RoleContextOptionVm
                {
                    Id = GetContextId(context),
                    Role = "tenantbilling",
                    GroupTitle = context.TenantName ?? "Tenant account",
                    Title = context.TenantRole ?? "Tenant member",
                    Description = "Tenant subscription and billing workspace"
                });
            }
        }

        // Keep the building groups in their original order but show each
        // building's apartments by number (they arrive in authorization order).
        return options
            .GroupBy(option => (option.Role, option.GroupTitle))
            .SelectMany(group => group.OrderBy(option => option.SortNumber))
            .ToList();
    }
}
