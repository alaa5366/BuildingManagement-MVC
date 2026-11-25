using System.ComponentModel.DataAnnotations;
using BuildingManagementMvc.Data.Entities;

namespace BuildingManagementMvc.Models;

/// <summary>Public form for requesting a product demonstration.</summary>
public sealed class DemoRequestCreateVm
{
    [Required, StringLength(120, MinimumLength = 2)]
    public string Name { get; set; } = "";

    [StringLength(160, MinimumLength = 2)]
    public string Organization { get; set; } = "";

    [Required, EmailAddress, StringLength(254)]
    public string Email { get; set; } = "";

    [StringLength(32)]
    public string? Phone { get; set; }

    [StringLength(32)]
    public string? BuildingCountRange { get; set; }

    [StringLength(1000)]
    public string? Message { get; set; }

    // Non-persisted campaign tags are copied into the internal request note on submit.
    public string? UtmSource { get; set; }
    public string? UtmMedium { get; set; }
    public string? UtmCampaign { get; set; }

    public bool PrivacyConsent { get; set; }

    // Deliberately hidden from real visitors; bots that fill it are silently discarded.
    [StringLength(200)]
    public string? Website { get; set; }
}

/// <summary>SuperAdmin-only list of prospective customer demo requests.</summary>
public sealed class DemoRequestAdminIndexVm
{
    public DemoRequestStatus? StatusFilter { get; set; }
    public Dictionary<DemoRequestStatus, int> StatusCounts { get; set; } = new();
    public List<DemoRequestAdminItemVm> Requests { get; set; } = new();
}

/// <summary>One demo request shown to platform administrators.</summary>
public sealed class DemoRequestAdminItemVm
{
    public Guid DemoRequestId { get; set; }
    public string Name { get; set; } = "";
    public string Organization { get; set; } = "";
    public string Email { get; set; } = "";
    public string? Phone { get; set; }
    public string? BuildingCountRange { get; set; }
    public string? Message { get; set; }
    public DemoRequestStatus Status { get; set; }
    public DateTime SubmittedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = Array.Empty<byte>();
}
