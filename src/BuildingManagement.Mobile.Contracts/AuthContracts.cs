namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileLoginRequest(string Identifier, string Credential, string? Role, string? BuildingId = null, string? ApartmentId = null, string Culture = "ar-EG", string DeviceId = "", string? AccountContextId = null);
public sealed record MobileContextDto(string Role, string DisplayName, string? BuildingId, string? ApartmentId, Guid? TenantId, IReadOnlyList<string> Permissions, string? BuildingName = null, string? BuildingNumber = null, int? ApartmentNumber = null, string? ApartmentLabel = null, string? AccountContextId = null);
public sealed record MobileLoginResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc, MobileContextDto Context, IReadOnlyList<MobileContextDto> AvailableContexts, bool RequiresContextSelection = false, bool RequiresMfa = false, string? MfaChallengeToken = null);
public sealed record MobileMfaVerifyRequest(string ChallengeToken, string Code, string DeviceId = "");
public sealed record MobileRefreshRequest(string RefreshToken, string DeviceId = "");
public sealed record MobileRefreshResponse(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAtUtc);
public sealed record MobileLogoutRequest(string RefreshToken);
public sealed record MobileMeResponse(string AccountId, string DisplayName, string Role, string? BuildingId, string? ApartmentId, Guid? TenantId, IReadOnlyList<string> Permissions, string? BuildingName = null, string? BuildingNumber = null, int? ApartmentNumber = null, string? ApartmentLabel = null, string? FloorLabel = null, bool MustChangePin = false);
