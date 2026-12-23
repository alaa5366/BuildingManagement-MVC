using System.Text.RegularExpressions;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>Guards the application model against reintroducing tables retired by the target-schema cutover.</summary>
public sealed class LegacySchemaReferenceTests
{
    [Fact]
    public void AppDbContext_DoesNotMapRetiredTablesOrExposeLegacyDbSets()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);
        var source = File.ReadAllText(Path.Combine(
            root!, "src", "BuildingManagement.Web", "Data", "AppDbContext.cs"));

        var retiredTables = new[]
        {
            "Users", "UserPermissions", "BuildingAdmins", "Expenses", "Revenues",
            "MonthlyApartmentShares", "Deposits", "DepositEditHistory", "WalletAdjustments",
            "AuditLog", "Notifications", "PollVotes", "MaintenanceRecords", "QrTokens",
            "QrUsages", "Presence", "GlobalSettings", "ScheduledBackupSettings",
            "BackupHistory", "SyncPendingChanges", "Residents", "Dvrs", "Cameras"
        };

        foreach (var table in retiredTables)
        {
            Assert.DoesNotMatch(
                new Regex($@"DbSet\s*<[^>]+>\s+{Regex.Escape(table)}\b", RegexOptions.IgnoreCase),
                source);
            Assert.DoesNotMatch(
                new Regex($@"ToTable\s*\(\s*""{Regex.Escape(table)}""", RegexOptions.IgnoreCase),
                source);
        }
    }

    [Fact]
    public void LegacySqlAuthenticationAndStoreImplementationsAreNotPresent()
    {
        var root = FindRepositoryRoot();
        Assert.NotNull(root);
        foreach (var relativePath in new[]
        {
            Path.Combine("Services", "SqlAuthService.cs"),
            Path.Combine("Services", "UsersService.cs"),
            Path.Combine("Data", "UserSqlStore.cs"),
            Path.Combine("Data", "UserSqlMapper.cs"),
            Path.Combine("Data", "ResidentSqlStore.cs")
        })
        {
            // Search recursively: source files are organized in feature folders,
            // so checking only one fixed path would miss a reintroduced legacy file.
            var fileName = Path.GetFileName(relativePath);
            var matches = Directory
                .EnumerateFiles(root!, fileName, SearchOption.AllDirectories)
                .Where(path => !IsBuildOutput(root!, path))
                .ToList();
            Assert.True(matches.Count == 0,
                relativePath + " must not exist. Found: " + string.Join(", ", matches));
        }
    }

    private static bool IsBuildOutput(string root, string path)
    {
        var parts = Path.GetRelativePath(root, path)
            .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        return parts.Any(part => part is "bin" or "obj" or ".git" or "node_modules");
    }

    private static string? FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "BuildingManagementMvc.slnx")))
            directory = directory.Parent;
        return directory?.FullName;
    }
}
