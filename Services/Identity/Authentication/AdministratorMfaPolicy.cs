namespace BuildingManagementMvc.Services;

/// <summary>Defines whether an administrator role is forced to enroll in a second factor.</summary>
public static class AdministratorMfaPolicy
{
    /// <summary>Administrator MFA is optional; enabled accounts must still complete verification.</summary>
    public static bool RequiresMfa(string? role) => false;
}
