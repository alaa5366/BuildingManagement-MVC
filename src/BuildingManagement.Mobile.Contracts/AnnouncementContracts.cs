namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileAnnouncementCreateRequest(string Title, string Body);
public sealed record MobileAnnouncementCreatedResponse(string Id, int RecipientCount, DateTimeOffset CreatedAtUtc);
