namespace BuildingManagementMvc.Models;

/// <summary>Configuration for the shared asynchronous person/account lookup control.</summary>
public sealed class IdentityLookupPickerVm
{
    public string FieldName { get; set; } = "accountId";
    public string Entity { get; set; } = "account";
    public string Placeholder { get; set; } = "ابحث بالاسم أو الهاتف أو البريد الإلكتروني...";
    public string Purpose { get; set; } = "any";
    public string? ContextId { get; set; }
    public string? SelectedId { get; set; }
    public string? RoleFilter { get; set; } = "all";
    public bool Required { get; set; }
}
