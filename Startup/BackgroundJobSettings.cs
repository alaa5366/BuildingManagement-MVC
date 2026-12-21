namespace BuildingManagementMvc.Startup;

/// <summary>
/// Decides which background jobs run in the current environment.
/// </summary>
public static class BackgroundJobSettings
{
    /// <summary>Configuration key that switches the scheduled backup job on or off.</summary>
    public const string BackupSchedulerKey = "Backup:Scheduler:Enabled";

    /// <summary>
    /// The scheduled backup job (which also applies the backup retention policy and can delete the oldest
    /// backup files) runs everywhere except Development. A local run against a real database must never take
    /// backups or prune old ones as a side effect; set <c>Backup:Scheduler:Enabled=true</c> to opt in locally,
    /// or <c>false</c> to opt out of it elsewhere.
    /// </summary>
    public static bool IsBackupSchedulerEnabled(IConfiguration configuration, IHostEnvironment environment) =>
        configuration.GetValue<bool?>(BackupSchedulerKey) ?? !environment.IsDevelopment();
}
