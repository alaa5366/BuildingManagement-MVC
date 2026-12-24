using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace BuildingManagement.Tests;

/// <summary>
/// Serializes the S08 coverage classes: each one boots the real web host, and the
/// application keeps process-wide static state (localization, identity policy) that
/// parallel hosts would race on.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MobileApiCoverageS08Collection
{
    /// <summary>The xUnit collection name.</summary>
    public const string Name = nameof(MobileApiCoverageS08Collection);
}

/// <summary>
/// Boots the real web pipeline (routing, JWT bearer authentication, authorization and the
/// mapped mobile endpoints) on a private in-memory database, so the mobile endpoint
/// handlers can be exercised without touching the shared SQL Server test database.
/// </summary>
public sealed class MobileApiCoverageS08Factory : WebApplicationFactory<Program>
{
    /// <summary>The test-only signing key shared with the host configuration.</summary>
    public const string SigningKey = "0123456789abcdef0123456789abcdef";

    /// <summary>The test-only allow-listed SuperAdmin email.</summary>
    public const string SuperAdminEmail = "superadmin@example.invalid";

    private readonly string _databaseName = "coverage-s08-" + Guid.NewGuid().ToString("N");
    private readonly string _dataProtectionPath = Path.Combine(
        Path.GetTempPath(), "bm-coverage-s08-keys-" + Guid.NewGuid().ToString("N"));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");

        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                // Never used: the DbContext factory below is replaced with the in-memory provider.
                ["ConnectionStrings:Default"] = "Server=(local);Database=CoverageS08;Trusted_Connection=True;",
                // Test-only values: production secrets never belong in tests.
                ["Encryption:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Qr:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Excel:SecretKey"] = "0123456789abcdef0123456789abcdef",
                ["Jwt:SigningKey"] = SigningKey,
                ["Cloudinary:CloudName"] = "test",
                ["Cloudinary:ApiKey"] = "test",
                ["Cloudinary:ApiSecret"] = "test",
                ["Auth:SuperAdminEmails"] = SuperAdminEmail,
                ["MobileApi:WebBaseUrl"] = "https://example.test",
                ["DataProtection:KeysPath"] = _dataProtectionPath,
                ["Backup:Scheduler:Enabled"] = "false"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            // Background jobs must not run during endpoint tests.
            foreach (var descriptor in services
                .Where(d => d.ServiceType == typeof(IHostedService))
                .Where(d => d.ImplementationType == typeof(BackupScheduler) ||
                            d.ImplementationType == typeof(TenantSubscriptionLifecycleService))
                .ToList())
            {
                services.Remove(descriptor);
            }

            services.RemoveAll<IDbContextFactory<AppDbContext>>();
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<DbContextOptions>();
            services.RemoveAll<IDbContextOptionsConfiguration<AppDbContext>>();
            services.AddDbContextFactory<AppDbContext>(options => options
                .UseInMemoryDatabase(_databaseName)
                .ConfigureWarnings(warnings => warnings.Ignore(InMemoryEventId.TransactionIgnoredWarning)));
        });
    }

    /// <summary>Creates a fresh context over this factory's private in-memory database.</summary>
    public AppDbContext CreateDbContext() =>
        Services.GetRequiredService<IDbContextFactory<AppDbContext>>().CreateDbContext();

    /// <summary>
    /// Creates a signed mobile bearer token carrying the claims the mobile pipeline reads.
    /// Claims with no value are omitted so tests can exercise the missing-claim guards.
    /// </summary>
    public string CreateToken(
        Guid accountId,
        string role,
        string? buildingId = null,
        string? apartmentId = null,
        Guid? tenantId = null,
        string? securityStamp = null,
        string name = "Coverage User",
        string? email = null,
        IEnumerable<string>? permissions = null,
        bool impersonated = false,
        DateTimeOffset? mfaVerifiedAt = null,
        bool includeAccountId = true)
    {
        var configuration = Services.GetRequiredService<IConfiguration>();
        var bearer = Services.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get("MobileBearer");
        var issuer = bearer.TokenValidationParameters.ValidIssuer ?? configuration["MobileApi:Issuer"] ?? "BuildingManagement.Mobile.Api";
        var audience = bearer.TokenValidationParameters.ValidAudience ?? configuration["MobileApi:Audience"] ?? "BuildingManagement.Mobile";
        var key = bearer.TokenValidationParameters.IssuerSigningKey
            ?? new SymmetricSecurityKey(Encoding.UTF8.GetBytes(configuration["Jwt:SigningKey"] ?? SigningKey));
        var now = DateTime.UtcNow;

        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, name),
            new(ClaimTypes.Role, role),
            new("context_role", role)
        };
        if (includeAccountId) claims.Add(new Claim(ClaimTypes.NameIdentifier, accountId.ToString("D")));
        if (email is not null) claims.Add(new Claim(ClaimTypes.Email, email));
        if (buildingId is not null) claims.Add(new Claim("building_id", buildingId));
        if (apartmentId is not null) claims.Add(new Claim("apartment_id", apartmentId));
        if (tenantId is not null) claims.Add(new Claim("tenant_id", tenantId.Value.ToString("D")));
        if (securityStamp is not null)
        {
            claims.Add(new Claim("security_stamp", securityStamp));
            claims.Add(new Claim("securityStamp", securityStamp));
        }
        if (impersonated) claims.Add(new Claim("impersonated", "true"));
        if (mfaVerifiedAt is not null)
            claims.Add(new Claim("mfaVerifiedAtUtc", mfaVerifiedAt.Value.UtcDateTime.ToString("O")));
        if (permissions is not null)
            claims.AddRange(permissions.Select(permission => new Claim("perm", permission)));

        var token = new JwtSecurityToken(issuer, audience, claims, now.AddMinutes(-1), now.AddMinutes(10),
            new SigningCredentials(key, SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    /// <summary>Creates an HTTP client that sends the supplied bearer token.</summary>
    public HttpClient CreateClient(string accessToken)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Authorization = new("Bearer", accessToken);
        return client;
    }
}
