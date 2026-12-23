using BuildingManagementMvc.Services;
using System.Globalization;

namespace BuildingManagementMvc.Startup;

/// <summary>
/// The explicit <c>--bootstrap-superadmins</c> maintenance command.
/// </summary>
public static class SuperAdminBootstrap
{
    /// <summary>
    /// Bootstraps the two allow-listed SuperAdmin accounts. Credentials come from
    /// environment variables and are never written to configuration, logs or source control.
    /// </summary>
    public static async Task RunAsync(WebApplication app)
    {
        var connectionBuilder = new System.Data.Common.DbConnectionStringBuilder
        {
            ConnectionString = ConfigSecrets.Require(app.Configuration, "ConnectionStrings:Default")
        };
        var databaseName = connectionBuilder.TryGetValue("Initial Catalog", out var initialCatalog)
            ? Convert.ToString(initialCatalog, CultureInfo.InvariantCulture)
            : connectionBuilder.TryGetValue("Database", out var database)
                ? Convert.ToString(database, CultureInfo.InvariantCulture)
                : null;
        if (!string.Equals(databaseName, "BuildingManagement_RestoreTest", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                "SuperAdmin bootstrap is restricted to the BuildingManagement_RestoreTest database.");

        var hotmailEmail = Environment.GetEnvironmentVariable("BM_SUPERADMIN_HOTMAIL_EMAIL");
        var gmailEmail = Environment.GetEnvironmentVariable("BM_SUPERADMIN_GMAIL_EMAIL");
        var hotmailPassword = Environment.GetEnvironmentVariable("BM_SUPERADMIN_HOTMAIL_PASSWORD");
        var gmailPassword = Environment.GetEnvironmentVariable("BM_SUPERADMIN_GMAIL_PASSWORD");
        if (string.IsNullOrWhiteSpace(hotmailEmail) || string.IsNullOrWhiteSpace(gmailEmail) ||
            string.IsNullOrWhiteSpace(hotmailPassword) || hotmailPassword.Length < 14 ||
            string.IsNullOrWhiteSpace(gmailPassword) || gmailPassword.Length < 14)
            throw new InvalidOperationException(
                "BM_SUPERADMIN_HOTMAIL_EMAIL, BM_SUPERADMIN_GMAIL_EMAIL and both passwords must be supplied (passwords minimum 14 characters).");

        using var bootstrapScope = app.Services.CreateScope();
        var identityAuth = bootstrapScope.ServiceProvider.GetRequiredService<IdentityAccountAuthenticationService>();
        var hotmailCreated = await identityAuth.BootstrapSuperAdminAsync(hotmailEmail, hotmailPassword);
        var gmailCreated = await identityAuth.BootstrapSuperAdminAsync(gmailEmail, gmailPassword);

        Console.WriteLine($"Hotmail SuperAdmin bootstrap: {(hotmailCreated ? "created" : "not changed — verify account/role/credential state")}");
        Console.WriteLine($"Gmail SuperAdmin bootstrap: {(gmailCreated ? "created" : "not changed — verify account/role/credential state")}");
        if (!hotmailCreated || !gmailCreated)
            throw new InvalidOperationException("One or more SuperAdmin accounts were not bootstrapped. Review the account state before retrying.");
    }
}
