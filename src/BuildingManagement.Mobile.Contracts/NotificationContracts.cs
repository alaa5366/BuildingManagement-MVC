namespace BuildingManagement.Mobile.Contracts;

public sealed record MobileMarkAllReadResponse(int MarkedCount);

public sealed record MobileNotificationDto(
    string Id,
    DateTimeOffset CreatedAtUtc,
    string Type,
    string Title,
    string Body,
    bool IsRead,
    DateTimeOffset? ReadAtUtc);

public sealed record MobileNotificationsPageResponse(
    IReadOnlyList<MobileNotificationDto> Items,
    int CurrentPage,
    int PageSize,
    int TotalItems,
    int TotalPages,
    int UnreadCount);
