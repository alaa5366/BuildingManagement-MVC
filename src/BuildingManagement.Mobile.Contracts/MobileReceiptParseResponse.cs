namespace BuildingManagement.Mobile.Contracts;

/// <summary>OCR suggestions extracted from a resident receipt. These values are never payment approval.</summary>
public sealed record MobileReceiptParseResponse(
    bool Success,
    decimal? Amount,
    string? Note,
    string? Status,
    string? Reference,
    string? Date,
    string? Message,
    string? RawText);
