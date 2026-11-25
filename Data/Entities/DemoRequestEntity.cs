namespace BuildingManagementMvc.Data.Entities;

/// <summary>Review lifecycle for a public product demonstration request.</summary>
public enum DemoRequestStatus : byte
{
    New = 0,
    Contacted = 1,
    Qualified = 2,
    Closed = 3,
    Spam = 4
}

/// <summary>Minimal contact details voluntarily submitted by a prospective customer.</summary>
public sealed class DemoRequestEntity
{
    public Guid DemoRequestId { get; set; }
    public string Name { get; set; } = "";
    public string Organization { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string? BuildingCountRange { get; set; }
    public string? Message { get; set; }
    public DemoRequestStatus Status { get; set; } = DemoRequestStatus.New;
    public DateTime SubmittedAtUtc { get; set; }
    public DateTime PrivacyConsentAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
