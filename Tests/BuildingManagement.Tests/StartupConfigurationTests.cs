using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Moq;
using Xunit;
using BuildingManagementMvc.Startup;

namespace BuildingManagement.Tests;

/// <summary>
/// Startup behaviour that has already surprised someone once: a local run silently took scheduled backups
/// (and applied backup retention, deleting old files) on whatever database it was connected to, and an
/// environment variable could not override a user-secret.
/// </summary>
public class StartupConfigurationTests
{
    private static IHostEnvironment Environment(string name)
    {
        var environment = new Mock<IHostEnvironment>();
        environment.SetupGet(x => x.EnvironmentName).Returns(name);
        return environment.Object;
    }

    private static IConfiguration Configuration(string? schedulerEnabled)
    {
        var values = new Dictionary<string, string?>();
        if (schedulerEnabled != null)
            values[BackgroundJobSettings.BackupSchedulerKey] = schedulerEnabled;
        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    [Theory]
    [InlineData("Development", false)]
    [InlineData("Production", true)]
    [InlineData("Staging", true)]
    public void Backup_scheduler_is_off_by_default_only_in_development(string environment, bool expected)
    {
        Assert.Equal(expected, BackgroundJobSettings.IsBackupSchedulerEnabled(Configuration(null), Environment(environment)));
    }

    [Theory]
    [InlineData("Development", "true", true)]
    [InlineData("Production", "false", false)]
    [InlineData("Staging", "false", false)]
    public void Backup_scheduler_setting_overrides_the_environment_default(string environment, string configured, bool expected)
    {
        Assert.Equal(expected, BackgroundJobSettings.IsBackupSchedulerEnabled(Configuration(configured), Environment(environment)));
    }

    [Fact]
    public void Program_does_not_register_user_secrets_a_second_time()
    {
        // WebApplication.CreateBuilder already adds user secrets in Development, below environment variables and
        // the command line. A second AddUserSecrets call in Program.cs would rank them above both.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "BuildingManagementMvc.slnx")))
            dir = dir.Parent;
        if (dir == null) return;

        var program = File.ReadAllText(
            Path.Combine(dir.FullName, "src", "BuildingManagement.Web", "Program.cs"));
        Assert.DoesNotContain("AddUserSecrets", program);
    }
}
