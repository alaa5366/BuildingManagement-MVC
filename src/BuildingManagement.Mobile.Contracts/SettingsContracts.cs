namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileNotificationPreferencesDto(bool WhatsApp, bool Email, bool InApp);
public sealed record MobileMfaSetupResponse(string SetupToken, string Secret, string ProvisioningUri, DateTimeOffset ExpiresAtUtc);
public sealed record MobileMfaEnableRequest(string SetupToken, string Code);
public sealed record MobileMfaDisableRequest(string Code);
public sealed record MobileMfaSettingsVerifyRequest(string Code);
public sealed record MobileMfaRecoveryCodesResponse(IReadOnlyList<string> RecoveryCodes);

public sealed record MobileOwnSettingsResponse(
    string DisplayName, string? LegalName, string? PrimaryEmail, string? PrimaryPhone,
    string? Whatsapp, string? PhotoUrl, string Language, string PreferredPaymentMethod,
    MobileNotificationPreferencesDto NotificationPreferences, bool TwoFactorEnabled,
    bool CanManageTwoFactor, bool CanDisableTwoFactor,
    string? LoginEmail, string? ExternalProvider, byte AccountStatus,
    DateTime? TwoFactorEnrolledAtUtc, DateTime? TwoFactorLastVerifiedAtUtc,
    bool MustChangePin, int UnusedRecoveryCodes, string? ApartmentLabel, int? ApartmentNumber,
    string? UpdatedAt, string? UpdatedBy, DateTime CreatedAtUtc, DateTime? LastLoginAtUtc);

public sealed record MobileOwnSettingsUpdateRequest(
    string DisplayName, string? LegalName, string? PrimaryEmail, string? PrimaryPhone,
    string? Whatsapp, string? PhotoUrl, string? ApartmentLabel,
    string Language, string PreferredPaymentMethod,
    MobileNotificationPreferencesDto NotificationPreferences, string? CurrentPin,
    string? NewPin, string? ConfirmNewPin);

public sealed record MobileBuildingOptionDto(string Id, string Name, string BuildingNumber);

public sealed record MobileBuildingSettingsResponse(
    string DisplayName, string Address, string WhatsappNumber, int InvoiceDayOfMonth,
    string ExpenseDistribution, int VotingQuorumPercent, string Currency,
    string? UpdatedAt, string? UpdatedBy);

public sealed record MobileBuildingSettingsUpdateRequest(
    string DisplayName, string Address, string WhatsappNumber, int InvoiceDayOfMonth,
    string ExpenseDistribution, int VotingQuorumPercent, string Currency);

public sealed record MobileGlobalSettingsResponse(
    string AppName, string DefaultLanguage, bool EnablePolls, bool EnableMaintenance,
    bool EnableOcr, bool EnableQrAccess, bool EnableWhatsApp, int SessionTimeoutDays,
    int MaxPinAttempts, bool WhatsAppIntegrationConfigured, bool CloudinaryConfigured,
    string? UpdatedAt, string? UpdatedBy);

public sealed record MobileGlobalSettingsUpdateRequest(
    string AppName, string DefaultLanguage, bool EnablePolls, bool EnableMaintenance,
    bool EnableOcr, bool EnableQrAccess, bool EnableWhatsApp, int SessionTimeoutDays,
    int MaxPinAttempts,
    string? WhatsappApiToken = null, string? WhatsappPhoneId = null,
    string? CloudinaryCloudName = null, string? CloudinaryApiKey = null);
