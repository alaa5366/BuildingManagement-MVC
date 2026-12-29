using BuildingManagement.Mobile.Application;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Authorization.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Authentication;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Xunit;

namespace BuildingManagement.Mobile.Tests;

public sealed class MobileApiAuthorizationMetadataTests
{
    [Fact]
    public async Task EverySettingsAndMfaEndpoint_RequiresTheMobileBearerPolicy()
    {
        var builder = WebApplication.CreateBuilder();
        builder.Services.AddAuthentication();
        builder.Services.AddSingleton<IServiceProviderIsService, MetadataOnlyServiceProbe>();
        builder.Services.AddSingleton<MobileSessionStore>(_ => null!);
        builder.Services.AddSingleton<MobileAuthenticationService>(_ => null!);
        builder.Services.AddSingleton<MobileTokenIssuer>(_ => null!);
        builder.Services.AddSingleton<MobileMfaChallengeStore>(_ => null!);
        builder.Services.AddSingleton<TwoFactorService>(_ => null!);
        builder.Services.AddSingleton<IDbContextFactory<AppDbContext>>(_ => null!);
        builder.Services.AddSingleton<MobileRequestAuthorizer>(_ => null!);
        builder.Services.AddSingleton<TargetQrService>(_ => null!);
        builder.Services.AddSingleton<ApartmentRecoveryService>(_ => null!);
        builder.Services.AddSingleton<ApartmentWelcomeService>(_ => null!);
        builder.Services.AddSingleton<TargetWhatsAppService>(_ => null!);
        builder.Services.AddSingleton<QrGeneratorService>(_ => null!);
        builder.Services.AddSingleton<QrAuthService>(_ => null!);
        builder.Services.AddSingleton<QrTokenStoreService>(_ => null!);
        builder.Services.AddSingleton<SettingsService>(_ => null!);
        builder.Services.AddSingleton<BuildingsService>(_ => null!);
        builder.Services.AddSingleton<TenantFeatureEntitlementService>(_ => null!);
        builder.Services.AddSingleton<TargetNotificationsService>(_ => null!);
        builder.Services.AddSingleton<TargetMaintenanceService>(_ => null!);
        builder.Services.AddSingleton<TargetWalletReadService>(_ => null!);
        builder.Services.AddSingleton<TargetDepositWorkflowService>(_ => null!);
        builder.Services.AddSingleton<TargetAccountIdentityResolver>(_ => null!);
        builder.Services.AddSingleton<InvoiceService>(_ => null!);
        builder.Services.AddSingleton<InvoicePdfService>(_ => null!);
        builder.Services.AddSingleton<QrSecurityService>(_ => null!);
        builder.Services.AddSingleton<CloudinaryService>(_ => null!);
        builder.Services.AddSingleton<WalletReceiptAccessService>(_ => null!);
        builder.Services.AddSingleton<TargetPollsService>(_ => null!);
        builder.Services.AddSingleton<DvrService>(_ => null!);
        builder.Services.AddSingleton<MediaMtxService>(_ => null!);
        builder.Services.AddSingleton<TargetFinanceReadService>(_ => null!);
        builder.Services.AddSingleton<TargetExpenseRevenueWorkflowService>(_ => null!);
        builder.Services.AddSingleton<AccountManagementService>(_ => null!);
        builder.Services.AddSingleton<AdminManagementService>(_ => null!);
        builder.Services.AddSingleton<LanguageAdministrationService>(_ => null!);
        builder.Services.AddSingleton<TenantBillingService>(_ => null!);
        builder.Services.AddSingleton<MobileStreamTokenService>(_ => null!);
        builder.Services.AddSingleton<IHttpClientFactory>(_ => null!);
        builder.Services.AddSingleton<TenantSubscriptionAdministrationService>(_ => null!);
        builder.Services.AddSingleton<TenantPlatformStatusService>(_ => null!);
        builder.Services.AddSingleton<IPasswordHasher>(_ => null!);
        builder.Services.AddSingleton<IAuditLogger>(_ => null!);
        builder.Services.AddMemoryCache();
        builder.Services.AddAuthorization(options => options.AddPolicy("MobileBearer", policy =>
            policy.AddAuthenticationSchemes("MobileBearer").RequireAuthenticatedUser()));

        await using var app = builder.Build();
        app.MapMobileApi(new ConfigurationBuilder().Build(), app.Environment);

        var endpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/settings/", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();

        Assert.Equal(11, endpoints.Length);
        foreach (var endpoint in endpoints)
        {
            var authorization = endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>();
            Assert.Contains(authorization, metadata => metadata.Policy == "MobileBearer");
        }

        var financeEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/finance/", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(11, financeEndpoints.Length);
        foreach (var endpoint in financeEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var financeCategoryEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/finance/categories", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(5, financeCategoryEndpoints.Length);
        foreach (var endpoint in financeCategoryEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var financialReportEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/reports/financial", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(2, financialReportEndpoints.Length);
        foreach (var endpoint in financialReportEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var languageAdminEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/platform/languages", StringComparison.OrdinalIgnoreCase) == true
                || endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/platform/translations", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(9, languageAdminEndpoints.Length);
        foreach (var endpoint in languageAdminEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var excelTranslationEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/api/v1/mobile/platform/translations/", StringComparison.OrdinalIgnoreCase) == true
                && endpoint.RoutePattern.RawText.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.Equal(3, excelTranslationEndpoints.Length);
        foreach (var endpoint in excelTranslationEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var permissionAdminEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/platform/permissions", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(4, permissionAdminEndpoints.Length);
        foreach (var endpoint in permissionAdminEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var qrEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/qr/", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        // Resident QR endpoints plus the admin QR access-link listing endpoint.
        Assert.Equal(4, qrEndpoints.Length);
        foreach (var endpoint in qrEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var residentHomeEndpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText?.Contains("/resident/home-summary", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(residentHomeEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var announcementEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/announcements", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(2, announcementEndpoints.Length);
        foreach (var endpoint in announcementEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var buildingManagementEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/building-management", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        // Existing building-management routes plus quick QR, recovery QR issue/revoke, and welcome draft.
        Assert.Equal(12, buildingManagementEndpoints.Length);
        foreach (var endpoint in buildingManagementEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");
        var residentManagementEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/admin/residents", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        // Includes the newly added building-scoped resident delete route.
        Assert.Equal(6, residentManagementEndpoints.Length);
        foreach (var endpoint in residentManagementEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");
        var mediaEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/media/dvrs", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        // Includes DVR collection, DVR CRUD/delete, camera CRUD, and camera stream endpoints.
        Assert.Equal(8, mediaEndpoints.Length);
        foreach (var endpoint in mediaEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var maintenanceEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/maintenance", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(7, maintenanceEndpoints.Length);
        foreach (var endpoint in maintenanceEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var pollEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/polls", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(5, pollEndpoints.Length);
        foreach (var endpoint in pollEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");


        var superAdminAccountEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/superadmin/accounts", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(3, superAdminAccountEndpoints.Length);
        foreach (var endpoint in superAdminAccountEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");
        var superAdminAdminEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/superadmin/admins", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(6, superAdminAdminEndpoints.Length);
        foreach (var endpoint in superAdminAdminEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var superAdminBuildingEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/superadmin/buildings", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        // List/create/details/floor/apartment/update apartment + building update and delete.
        Assert.Equal(8, superAdminBuildingEndpoints.Length);
        foreach (var endpoint in superAdminBuildingEndpoints)
        {
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");
        }

        var superAdminDemoEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/superadmin/demo-requests", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(2, superAdminDemoEndpoints.Length);
        foreach (var endpoint in superAdminDemoEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");
        var walletEndpoint = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Single(endpoint => endpoint.RoutePattern.RawText?.Equals("/api/v1/mobile/wallet", StringComparison.OrdinalIgnoreCase) == true);
        Assert.Contains(walletEndpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");



        var phoneCorrectionEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.Contains("/phone-corrections", StringComparison.OrdinalIgnoreCase) == true
                || endpoint.RoutePattern.RawText?.EndsWith("/resident/phone-correction", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(3, phoneCorrectionEndpoints.Length);
        foreach (var endpoint in phoneCorrectionEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        var backupEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/platform/backups", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        Assert.Equal(8, backupEndpoints.Length);
        foreach (var endpoint in backupEndpoints)
            Assert.Contains(endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>(), metadata => metadata.Policy == "MobileBearer");

        // Every mobile API route must have the MobileBearer policy, except bootstrap,
        // health and logout routes, plus the HLS proxy which requires its own short-lived
        // signed camera token. This prevents accidental anonymous data endpoints.
        var routesUsingDedicatedAuthentication = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "/api/v1/mobile/auth/login",
            "/api/v1/mobile/auth/mfa/verify",
            "/api/v1/mobile/auth/refresh",
            "/api/v1/mobile/auth/logout",
            "/api/v1/mobile/health/ready",
            "/api/v1/mobile/info",
            // HLS segment/playlist proxy is protected by its own short-lived camera token.
            "/api/v1/mobile/media/stream"
        };
        var mobileEndpoints = ((IEndpointRouteBuilder)app).DataSources
            .SelectMany(source => source.Endpoints)
            .OfType<RouteEndpoint>()
            .Where(endpoint => endpoint.RoutePattern.RawText?.StartsWith("/api/v1/mobile/", StringComparison.OrdinalIgnoreCase) == true)
            .ToArray();
        var unprotectedRoutes = mobileEndpoints
            .Where(endpoint => !routesUsingDedicatedAuthentication.Contains(endpoint.RoutePattern.RawText ?? "")
                && !endpoint.Metadata.GetOrderedMetadata<IAuthorizeData>()
                    .Any(metadata => metadata.Policy == "MobileBearer"))
            .Select(endpoint => endpoint.RoutePattern.RawText)
            .Distinct()
            .OrderBy(route => route)
            .ToArray();
        Assert.Empty(unprotectedRoutes);

        var policyProvider = app.Services.GetRequiredService<IAuthorizationPolicyProvider>();
        var policy = await policyProvider.GetPolicyAsync("MobileBearer");
        Assert.NotNull(policy);
        Assert.Contains("MobileBearer", policy.AuthenticationSchemes);
        Assert.True(policy.Requirements.OfType<DenyAnonymousAuthorizationRequirement>().Any());
    }

    [Fact]
    public async Task MobileBearerPolicy_AuthenticatesSignedJwt_AndRejectsInvalidBearer()
    {
        const string issuer = "BuildingManagement.Mobile.Api.Tests";
        const string audience = "BuildingManagement.Mobile.Tests";
        var secret = Encoding.UTF8.GetBytes("mobile-api-test-signing-key-at-least-32-bytes");
        var signingKey = new SymmetricSecurityKey(secret);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddAuthentication().AddJwtBearer("MobileBearer", options =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = audience,
                ValidateIssuerSigningKey = true, IssuerSigningKey = signingKey,
                ValidateLifetime = true, ClockSkew = TimeSpan.Zero
            };
        });
        services.AddAuthorization(options => options.AddPolicy("MobileBearer", policy =>
            policy.AddAuthenticationSchemes("MobileBearer").RequireAuthenticatedUser()));
        await using var provider = services.BuildServiceProvider();
        var authorization = provider.GetRequiredService<IAuthorizationService>();
        var token = new JwtSecurityToken(issuer, audience,
            [new Claim(ClaimTypes.NameIdentifier, "test-account"), new Claim(ClaimTypes.Role, "resident")],
            notBefore: DateTime.UtcNow.AddMinutes(-1), expires: DateTime.UtcNow.AddMinutes(2),
            signingCredentials: new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256));
        var signedJwt = new JwtSecurityTokenHandler().WriteToken(token);

        using var validScope = provider.CreateScope();
        var validContext = new DefaultHttpContext { RequestServices = validScope.ServiceProvider };
        validContext.Request.Headers.Authorization = $"Bearer {signedJwt}";
        var validPrincipal = await validScope.ServiceProvider.GetRequiredService<IAuthenticationService>()
            .AuthenticateAsync(validContext, "MobileBearer");
        Assert.True(validPrincipal.Succeeded);
        Assert.True((await authorization.AuthorizeAsync(validPrincipal.Principal!, null, "MobileBearer")).Succeeded);

        using var invalidScope = provider.CreateScope();
        var invalidContext = new DefaultHttpContext { RequestServices = invalidScope.ServiceProvider };
        invalidContext.Request.Headers.Authorization = "Bearer not-a-valid-jwt";
        var invalidPrincipal = await invalidScope.ServiceProvider.GetRequiredService<IAuthenticationService>()
            .AuthenticateAsync(invalidContext, "MobileBearer");
        Assert.False(invalidPrincipal.Succeeded);
    }
}

internal sealed class MetadataOnlyServiceProbe : IServiceProviderIsService
{
    public bool IsService(Type serviceType) => true;
}
