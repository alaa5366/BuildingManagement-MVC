using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Services;
using BuildingManagementMvc.Startup;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the <c>--bootstrap-superadmins</c> command wiring: database-name restriction, credential
/// environment variables, the two-account bootstrap calls, and the console/exception outcomes.
/// </summary>
[Collection("SuperAdmin configuration")]
public sealed class StartupSuperAdminBootstrapCoverageS25
{
    private sealed class TestContextFactory(DbContextOptions<AppDbContext> options)
        : IDbContextFactory<AppDbContext>
    {
        public AppDbContext CreateDbContext() => new(options);
        public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(new AppDbContext(options));
    }

    private static readonly string[] EnvironmentNames =
    [
        "BM_SUPERADMIN_HOTMAIL_EMAIL", "BM_SUPERADMIN_GMAIL_EMAIL",
        "BM_SUPERADMIN_HOTMAIL_PASSWORD", "BM_SUPERADMIN_GMAIL_PASSWORD"
    ];

    private static DbContextOptions<AppDbContext> CreateOptions() =>
        new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("superadmin-bootstrap-" + Guid.NewGuid().ToString("N"))
            .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;

    private static WebApplication CreateApp(string? connectionString, DbContextOptions<AppDbContext> options)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = connectionString
        });
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(new TestContextFactory(options));
        builder.Services.AddSingleton<IPasswordHasher>(new BcryptPasswordHasher());
        builder.Services.AddScoped<IdentityAccountAuthenticationService>();
        return builder.Build();
    }

    private static async Task<(Exception? Error, string Output)> RunAsync(
        WebApplication app,
        string? hotmailEmail = null, string? gmailEmail = null,
        string? hotmailPassword = null, string? gmailPassword = null)
    {
        var previous = EnvironmentNames.Select(Environment.GetEnvironmentVariable).ToArray();
        var writer = new StringWriter();
        var originalOut = Console.Out;
        Exception? error = null;
        try
        {
            Environment.SetEnvironmentVariable(EnvironmentNames[0], hotmailEmail);
            Environment.SetEnvironmentVariable(EnvironmentNames[1], gmailEmail);
            Environment.SetEnvironmentVariable(EnvironmentNames[2], hotmailPassword);
            Environment.SetEnvironmentVariable(EnvironmentNames[3], gmailPassword);
            Console.SetOut(writer);
            try
            {
                await SuperAdminBootstrap.RunAsync(app);
            }
            catch (Exception ex)
            {
                error = ex;
            }
        }
        finally
        {
            Console.SetOut(originalOut);
            for (var i = 0; i < EnvironmentNames.Length; i++)
                Environment.SetEnvironmentVariable(EnvironmentNames[i], previous[i]);
        }

        return (error, writer.ToString());
    }

    private static async Task SeedAccountAsync(
        DbContextOptions<AppDbContext> options, string email, byte status = 1, bool archived = false)
    {
        var now = DateTime.UtcNow;
        var personId = Guid.NewGuid();
        await using var db = new AppDbContext(options);
        db.Persons.Add(new PersonEntity
        {
            PersonId = personId, DisplayName = "Super Admin", IsArchived = archived, CreatedAtUtc = now
        });
        db.UserAccounts.Add(new UserAccountEntity
        {
            AccountId = Guid.NewGuid(), PersonId = personId, AccountStatus = status,
            NormalizedEmail = email.ToUpperInvariant(), SecurityStamp = "before", CreatedAtUtc = now
        });
        await db.SaveChangesAsync();
    }

    private const string RestoreTestConnection =
        "Server=.;Initial Catalog=BuildingManagement_RestoreTest;Integrated Security=true";

    [Fact]
    public async Task RunAsync_WithoutConnectionString_Fails()
    {
        using var app = CreateApp(null, CreateOptions());

        var (error, _) = await RunAsync(app);

        var invalid = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("ConnectionStrings:Default", invalid.Message);
    }

    [Theory]
    [InlineData("Server=.;Initial Catalog=OtherDatabase;Integrated Security=true")]
    [InlineData("Server=.;Integrated Security=true")]
    public async Task RunAsync_WhenDatabaseIsNotTheRestoreTestDatabase_Fails(string connectionString)
    {
        using var app = CreateApp(connectionString, CreateOptions());

        var (error, _) = await RunAsync(app);

        var invalid = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("BuildingManagement_RestoreTest", invalid.Message);
    }

    [Fact]
    public async Task RunAsync_AcceptsDatabaseKeywordAndThenRequiresCredentials()
    {
        using var app = CreateApp(
            "Server=.;Database=BuildingManagement_RestoreTest;Integrated Security=true", CreateOptions());

        var (error, _) = await RunAsync(app);

        var invalid = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("BM_SUPERADMIN_HOTMAIL_EMAIL", invalid.Message);
    }

    [Theory]
    [InlineData(null, null, null, null)]
    [InlineData("hotmail@example.invalid", "gmail@example.invalid", "short", "short")]
    [InlineData("hotmail@example.invalid", "gmail@example.invalid", "              ", "short")]
    public async Task RunAsync_RejectsMissingOrWeakCredentials(
        string? hotmailEmail, string? gmailEmail, string? hotmailPassword, string? gmailPassword)
    {
        using var app = CreateApp(RestoreTestConnection, CreateOptions());

        var (error, _) = await RunAsync(app, hotmailEmail, gmailEmail, hotmailPassword, gmailPassword);

        var invalid = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("both passwords must be supplied", invalid.Message);
    }

    [Fact]
    public async Task RunAsync_BootstrapsBothAllowListedAccounts()
    {
        SuperAdminIdentityPolicy.Configure("hotmail@example.invalid,gmail@example.invalid");
        var options = CreateOptions();
        await SeedAccountAsync(options, "hotmail@example.invalid");
        await SeedAccountAsync(options, "gmail@example.invalid");
        using var app = CreateApp(RestoreTestConnection, options);

        var (error, output) = await RunAsync(
            app, "hotmail@example.invalid", "gmail@example.invalid",
            "Hotmail-Password-42!", "Gmail-Password-42!");

        Assert.Null(error);
        Assert.Contains("Hotmail SuperAdmin bootstrap: created", output);
        Assert.Contains("Gmail SuperAdmin bootstrap: created", output);
        await using var db = new AppDbContext(options);
        Assert.Equal(2, await db.UserCredentials.CountAsync());
        Assert.Equal(2, await db.UserRoleAssignments.CountAsync());
        Assert.True(await db.RoleDefinitions.AnyAsync(role => role.RoleKey == "superadmin" && role.IsActive));
        Assert.All(await db.UserAccounts.ToListAsync(), account => Assert.NotEqual("before", account.SecurityStamp));
    }

    [Fact]
    public async Task RunAsync_WhenOneAccountCannotBeBootstrapped_Throws()
    {
        SuperAdminIdentityPolicy.Configure("hotmail@example.invalid,gmail@example.invalid");
        var options = CreateOptions();
        await SeedAccountAsync(options, "hotmail@example.invalid");
        using var app = CreateApp(RestoreTestConnection, options);

        var (error, output) = await RunAsync(
            app, "hotmail@example.invalid", "gmail@example.invalid",
            "Hotmail-Password-42!", "Gmail-Password-42!");

        var invalid = Assert.IsType<InvalidOperationException>(error);
        Assert.Contains("One or more SuperAdmin accounts were not bootstrapped", invalid.Message);
        Assert.Contains("Hotmail SuperAdmin bootstrap: created", output);
        Assert.Contains("Gmail SuperAdmin bootstrap: not changed", output);
    }

    [Fact]
    public async Task RunAsync_WithMatchingExistingCredential_SucceedsWithoutDuplicatingIt()
    {
        SuperAdminIdentityPolicy.Configure("hotmail@example.invalid,gmail@example.invalid");
        var hasher = new BcryptPasswordHasher();
        var options = CreateOptions();
        await SeedAccountAsync(options, "hotmail@example.invalid");
        await SeedAccountAsync(options, "gmail@example.invalid");
        Guid hotmailAccountId;
        await using (var db = new AppDbContext(options))
        {
            var account = await db.UserAccounts.SingleAsync(
                item => item.NormalizedEmail == "HOTMAIL@EXAMPLE.INVALID");
            hotmailAccountId = account.AccountId;
            db.UserCredentials.Add(new UserCredentialEntity
            {
                CredentialId = Guid.NewGuid(), AccountId = account.AccountId, CredentialType = 0,
                CredentialHash = hasher.Hash("Hotmail-Password-42!"), HashAlgorithm = "BCrypt.Net-Next",
                CreatedAtUtc = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        }
        using var app = CreateApp(RestoreTestConnection, options);

        var (error, output) = await RunAsync(
            app, "hotmail@example.invalid", "gmail@example.invalid",
            "Hotmail-Password-42!", "Gmail-Password-42!");

        Assert.Null(error);
        Assert.Contains("Hotmail SuperAdmin bootstrap: created", output);
        Assert.Contains("Gmail SuperAdmin bootstrap: created", output);
        await using var verify = new AppDbContext(options);
        Assert.Equal(2, await verify.UserCredentials.CountAsync());
        Assert.Equal(1, await verify.UserCredentials.CountAsync(
            credential => credential.AccountId == hotmailAccountId));
        Assert.Empty(await verify.UserRoleAssignments
            .Where(assignment => assignment.AccountId == hotmailAccountId).ToListAsync());
    }
}
