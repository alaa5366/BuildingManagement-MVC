using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;

namespace BuildingManagementMvc.Services;

/// <summary>Reads own, building and global settings.</summary>
public partial class SettingsService
{

    // ============================================================
    // Global Settings (الدوال الأصلية)
    // ============================================================
    /// <summary>Reads application settings from the canonical settings and protected-secret tables.</summary>
    public async Task<GlobalSettings> GetGlobalAsync()
    {
        await using var db = await _sqlFactory.CreateDbContextAsync();
        var entity = await db.GlobalApplicationSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.SettingsId == GlobalId);
        if (entity is null)
        {
            entity = new GlobalApplicationSettingsEntity
            {
                SettingsId = GlobalId,
                AppName = "نظام إدارة العمارات",
                DefaultLanguage = "ar",
                EnablePolls = true,
                EnableMaintenance = true,
                EnableOcr = true,
                EnableQrAccess = true,
                EnableWhatsApp = true,
                SessionTimeoutDays = 7,
                MaxPinAttempts = 5,
                StorageMode = "local",
                ImportedAtUtc = DateTime.UtcNow
            };
            db.GlobalApplicationSettings.Add(entity);
            await db.SaveChangesAsync();
        }

        return new GlobalSettings
        {
            Id = entity.SettingsId,
            AppName = entity.AppName,
            DefaultLanguage = entity.DefaultLanguage,
            WhatsappApiToken = await ReadGlobalSecretAsync(db, "whatsapp", "ApiToken"),
            WhatsappPhoneId = await ReadGlobalSecretAsync(db, "whatsapp", "PhoneId"),
            CloudinaryCloudName = await ReadGlobalSecretAsync(db, "cloudinary", "CloudName"),
            CloudinaryApiKey = await ReadGlobalSecretAsync(db, "cloudinary", "ApiKey"),
            FeatureFlags = new FeatureFlags
            {
                EnablePolls = entity.EnablePolls,
                EnableMaintenance = entity.EnableMaintenance,
                EnableOcr = entity.EnableOcr,
                EnableQrAccess = entity.EnableQrAccess,
                EnableWhatsApp = entity.EnableWhatsApp
            },
            Security = new SecuritySettings
            {
                SessionTimeoutDays = entity.SessionTimeoutDays,
                MaxPinAttempts = entity.MaxPinAttempts
            },
            UpdatedAt = entity.UpdatedAtUtc?.ToString("o"),
            UpdatedBy = entity.UpdatedByReference
        };
    }

    // ============================================================
    // Building Settings (الدوال الأصلية)
    // ============================================================
    /// <summary>
    /// Gets the building.
    /// </summary>
    public async Task<BuildingSettings> GetBuildingAsync(string buildingId)
    {
        await using var db = await _sqlFactory.CreateDbContextAsync();
        var entity = await db.BuildingSettings.AsNoTracking()
            .FirstOrDefaultAsync(x => x.BuildingId == buildingId);

        if (entity == null)
        {
            var building = await _buildings.GetByIdAsync(buildingId);
            if (building == null) throw new InvalidOperationException("building-not-found");

            return new BuildingSettings
            {
                DisplayName = building.Name,
                WhatsappNumber = building.AdminWhatsapp
            };
        }

        return new BuildingSettings
        {
            DisplayName = entity.DisplayName,
            Address = entity.Address,
            WhatsappNumber = entity.WhatsappNumber,
            InvoiceDayOfMonth = entity.InvoiceDayOfMonth,
            ExpenseDistribution = entity.ExpenseDistribution,
            VotingQuorumPercent = entity.VotingQuorumPercent,
            Currency = entity.Currency,
            UpdatedAt = entity.UpdatedAt?.ToString("o"),
            UpdatedBy = entity.UpdatedBy
        };
    }

    // ============================================================
    // Own Settings (الدوال الأصلية)
    // ============================================================
    /// <summary>
    /// Gets the own.
    /// </summary>
    public async Task<OwnSettings> GetOwnAsync(string uid, string? role = null,
        string? buildingId = null, string? apartmentId = null)
    {
        if (!Guid.TryParse(uid, out var accountId)) return new OwnSettings();

        await using var db = await _sqlFactory.CreateDbContextAsync();
        var identity = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where account.AccountId == accountId && account.AccountStatus == 1 && !person.IsArchived
            select new
            {
                account.AccountStatus,
                account.MustChangePin,
                account.NormalizedEmail,
                account.ExternalProvider,
                account.CreatedAtUtc,
                account.LastLoginAtUtc,
                person.LegalName,
                person.DisplayName,
                person.PrimaryEmail,
                person.PrimaryPhone,
                person.Whatsapp,
                person.PhotoUrl
            }).SingleOrDefaultAsync();

        if (identity is null) return new OwnSettings();

        var preferences = await db.UserPreferences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.AccountId == accountId && item.PreferenceKey == OwnPreferencesKey);
        OwnPreferencesDocument? savedPreferences = null;
        if (!string.IsNullOrWhiteSpace(preferences?.PreferenceJson))
        {
            try
            {
                savedPreferences = JsonSerializer.Deserialize<OwnPreferencesDocument>(preferences.PreferenceJson);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(ex, "Ignoring invalid personal preferences for account {AccountId}", accountId);
            }
        }

        var apartment = role == "resident" && !string.IsNullOrWhiteSpace(buildingId)
            && !string.IsNullOrWhiteSpace(apartmentId)
            ? await db.Apartments.AsNoTracking().FirstOrDefaultAsync(item =>
                item.BuildingId == buildingId && item.Id == apartmentId)
            : null;

        var twoFactor = await db.UserTwoFactorSettings.AsNoTracking()
            .SingleOrDefaultAsync(item => item.AccountId == accountId);
        var unusedRecoveryCodes = await db.UserRecoveryCodes.AsNoTracking()
            .CountAsync(item => item.AccountId == accountId && item.UsedAtUtc == null);

        var legacyLanguage = apartment?.Language;
        var requestedLanguage = savedPreferences?.Language ?? legacyLanguage;
        var enabledLanguages = await db.Languages.AsNoTracking()
            .Where(item => item.IsEnabled)
            .OrderByDescending(item => item.IsDefault)
            .ThenBy(item => item.SortOrder)
            .Select(item => item.CultureCode)
            .ToListAsync();
        var language = enabledLanguages.FirstOrDefault(item =>
                string.Equals(item, requestedLanguage, StringComparison.OrdinalIgnoreCase))
            ?? enabledLanguages.FirstOrDefault()
            ?? "ar";

        return new OwnSettings
        {
            LegalName = identity.LegalName ?? "",
            DisplayName = identity.DisplayName,
            PrimaryEmail = identity.PrimaryEmail,
            PrimaryPhone = identity.PrimaryPhone,
            Whatsapp = identity.Whatsapp,
            PhotoUrl = identity.PhotoUrl,
            LoginEmail = identity.NormalizedEmail,
            ExternalProvider = identity.ExternalProvider,
            AccountStatus = identity.AccountStatus,
            MustChangePin = identity.MustChangePin,
            CreatedAtUtc = identity.CreatedAtUtc,
            LastLoginAtUtc = identity.LastLoginAtUtc,
            TwoFactorEnabled = twoFactor?.IsEnabled ?? false,
            TwoFactorEnrolledAtUtc = twoFactor?.EnrolledAtUtc,
            TwoFactorLastVerifiedAtUtc = twoFactor?.LastVerifiedAtUtc,
            UnusedRecoveryCodes = unusedRecoveryCodes,
            ApartmentLabel = apartment?.Label,
            ApartmentNumber = apartment?.Number,
            Language = language,
            UiTheme = NormalizeOwnTheme(savedPreferences?.UiTheme),
            NotificationPreferences = savedPreferences?.NotificationPreferences ?? new NotificationPreferences
            {
                WhatsApp = apartment?.NotifyWhatsApp ?? true,
                Email = apartment?.NotifyEmail ?? false,
                InApp = apartment?.NotifyInApp ?? true
            },
            PreferredPaymentMethod = savedPreferences?.PreferredPaymentMethod
                ?? (string.IsNullOrWhiteSpace(apartment?.PreferredPaymentMethod) ? "instapay" : apartment.PreferredPaymentMethod),
            UpdatedAt = preferences?.UpdatedAtUtc.ToString("o") ?? apartment?.SettingsUpdatedAt?.ToString("o"),
            UpdatedBy = apartment?.SettingsUpdatedBy
        };
    }

    /// <summary>Returns the canonical person profile for an authenticated target account.</summary>
    public async Task<(string Name, string Phone, string Whatsapp)?> GetAccountProfileAsync(string uid)
    {
        if (!Guid.TryParse(uid, out var accountId)) return null;
        await using var db = await _sqlFactory.CreateDbContextAsync();
        var profile = await (
            from account in db.UserAccounts.AsNoTracking()
            join person in db.Persons.AsNoTracking() on account.PersonId equals person.PersonId
            where account.AccountId == accountId && account.AccountStatus == 1 && !person.IsArchived
            select new { person.DisplayName, Phone = person.PrimaryPhone ?? "", Whatsapp = person.Whatsapp ?? "" })
            .SingleOrDefaultAsync();
        return profile is null ? null : (profile.DisplayName, profile.Phone, profile.Whatsapp);
    }

    /// <summary>Gets the saved UI theme for the signed-in account (defaults to green).</summary>
    public async Task<string> GetOwnThemeAsync(string uid)
    {
        if (!Guid.TryParse(uid, out var accountId)) return "green";
        await using var db = await _sqlFactory.CreateDbContextAsync();
        var preferences = await db.UserPreferences.AsNoTracking()
            .SingleOrDefaultAsync(item => item.AccountId == accountId && item.PreferenceKey == OwnPreferencesKey);
        if (string.IsNullOrWhiteSpace(preferences?.PreferenceJson)) return "green";
        try
        {
            var doc = JsonSerializer.Deserialize<OwnPreferencesDocument>(preferences.PreferenceJson);
            return NormalizeOwnTheme(doc?.UiTheme);
        }
        catch (JsonException)
        {
            return "green";
        }
    }
}
