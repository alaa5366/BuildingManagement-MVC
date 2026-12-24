using System.Security.Claims;
using System.Text.Encodings.Web;
using BuildingManagementMvc.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace BuildingManagement.Tests;

/// <summary>
/// In-memory <see cref="IDbContextFactory{TContext}"/> used by the S06 mobile-endpoint
/// coverage host so no SQL Server instance is ever touched.
/// </summary>
public sealed class MobileCoverageS06DbContextFactory(DbContextOptions<AppDbContext> options)
    : IDbContextFactory<AppDbContext>
{
    /// <inheritdoc />
    public AppDbContext CreateDbContext() => new(options);

    /// <inheritdoc />
    public Task<AppDbContext> CreateDbContextAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new AppDbContext(options));
}

/// <summary>
/// Test authentication handler for the <c>MobileBearer</c> scheme. It turns request headers
/// into claims so each test can act as any account without minting a real JWT.
/// </summary>
public sealed class MobileCoverageS06AuthHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    /// <summary>Header carrying the account identifier; absent means anonymous.</summary>
    public const string AccountHeader = "X-Test-Account";
    /// <summary>Header carrying the role claim.</summary>
    public const string RoleHeader = "X-Test-Role";
    /// <summary>Header carrying the building scope claim.</summary>
    public const string BuildingHeader = "X-Test-Building";
    /// <summary>Header carrying the apartment scope claim.</summary>
    public const string ApartmentHeader = "X-Test-Apartment";
    /// <summary>Header carrying the tenant claim.</summary>
    public const string TenantHeader = "X-Test-Tenant";
    /// <summary>Header carrying the security stamp claim.</summary>
    public const string StampHeader = "X-Test-Stamp";
    /// <summary>Header carrying the e-mail claim.</summary>
    public const string EmailHeader = "X-Test-Email";
    /// <summary>Header marking an impersonated session when set to "true".</summary>
    public const string ImpersonatedHeader = "X-Test-Impersonated";
    /// <summary>Header marking a fresh MFA verification when set to "true".</summary>
    public const string FreshMfaHeader = "X-Test-FreshMfa";
    /// <summary>Header carrying comma-separated permission claims.</summary>
    public const string PermissionsHeader = "X-Test-Perms";
    /// <summary>Header that authenticates the caller but omits the account identifier claim.</summary>
    public const string OmitAccountIdHeader = "X-Test-Omit-AccountId";

    /// <inheritdoc />
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var account = Request.Headers[AccountHeader].ToString();
        if (string.IsNullOrWhiteSpace(account))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new List<Claim>();
        if (!string.Equals(Request.Headers[OmitAccountIdHeader].ToString(), "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim(ClaimTypes.NameIdentifier, account));
        Add(claims, ClaimTypes.Role, Request.Headers[RoleHeader].ToString());
        Add(claims, "building_id", Request.Headers[BuildingHeader].ToString());
        Add(claims, "apartment_id", Request.Headers[ApartmentHeader].ToString());
        Add(claims, "tenant_id", Request.Headers[TenantHeader].ToString());
        Add(claims, "securityStamp", Request.Headers[StampHeader].ToString());
        Add(claims, ClaimTypes.Email, Request.Headers[EmailHeader].ToString());
        if (string.Equals(Request.Headers[ImpersonatedHeader].ToString(), "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("impersonated", "true"));
        if (string.Equals(Request.Headers[FreshMfaHeader].ToString(), "true", StringComparison.OrdinalIgnoreCase))
            claims.Add(new Claim("mfaVerifiedAtUtc",
                DateTime.UtcNow.ToString("O", System.Globalization.CultureInfo.InvariantCulture)));
        foreach (var permission in Request.Headers[PermissionsHeader].ToString()
                     .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            claims.Add(new Claim("perm", permission));

        var identity = new ClaimsIdentity(claims, Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(
            new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }

    private static void Add(List<Claim> claims, string type, string value)
    {
        if (!string.IsNullOrWhiteSpace(value)) claims.Add(new Claim(type, value));
    }
}
