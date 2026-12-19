namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileTenantExtendRequest(int Days, string? Reason);
public sealed record MobileTenantStatusRequest(string Status, string? Reason);
