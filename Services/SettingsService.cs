using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Business logic for personal, building and global settings.
/// </summary>
public partial class SettingsService
{
    private readonly IDbContextFactory<AppDbContext> _sqlFactory;
    private readonly IAuditLogger _audit;
    private readonly BuildingsService _buildings;
    private readonly IEncryptionService _encryption;
    private readonly IPasswordHasher _hasher;
    private readonly SessionRevalidator? _sessionRevalidator;
    private readonly ILogger<SettingsService> _logger;
    private const string GlobalId = "global";
    private const string GlobalSecretScope = "global";
    private const string GlobalSecretKeyVersion = "application-secret-v1";

    /// <summary>
    /// Initializes a new instance of the <see cref="SettingsService"/> class.
    /// </summary>
    public SettingsService(
        IDbContextFactory<AppDbContext> sqlFactory,
        IAuditLogger audit,
        BuildingsService buildings,
        IEncryptionService encryption,
        IPasswordHasher hasher,
        ILogger<SettingsService> logger,
        SessionRevalidator? sessionRevalidator = null)
    {
        _sqlFactory = sqlFactory;
        _audit = audit;
        _buildings = buildings;
        _encryption = encryption;
        _hasher = hasher;
        _logger = logger;
        _sessionRevalidator = sessionRevalidator;
    }

    private async Task<string> ReadGlobalSecretAsync(AppDbContext db, string provider, string secretName)
    {
        var secret = await db.ProtectedIntegrationSecrets.AsNoTracking().SingleOrDefaultAsync(item =>
            item.ScopeType == 0 && item.ScopeReference == GlobalSecretScope
            && item.Provider == provider && item.SecretName == secretName && item.RevokedAtUtc == null);
        if (secret is null || secret.Ciphertext.Length == 0) return "";
        try
        {
            return _encryption.Decrypt(System.Text.Encoding.UTF8.GetString(secret.Ciphertext));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to decrypt global integration secret {Provider}/{SecretName}", provider, secretName);
            return "";
        }
    }

    private const string OwnPreferencesKey = "profile.settings.v1";

    private sealed class OwnPreferencesDocument
    {
        public string Language { get; set; } = "ar";
        public string UiTheme { get; set; } = "green";
        public NotificationPreferences NotificationPreferences { get; set; } = new();
        public string PreferredPaymentMethod { get; set; } = "instapay";
    }

    private static string NormalizeOwnTheme(string? theme)
    {
        var value = (theme ?? "").Trim().ToLowerInvariant();
        return value is "green" or "light" or "dark" or "ocean" ? value : "green";
    }
}
