using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Threading.RateLimiting;
using BuildingManagement.Mobile.Application;
using BuildingManagement.Mobile.Contracts;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.Extensions.Caching.Memory;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;


/// <summary>Signals that a refresh session's identity/tenant is no longer authorized; carries the account to revoke.</summary>
internal sealed class SessionReauthorizationFailedException(string accountId)
    : Exception($"The mobile session for account '{accountId}' is no longer authorized.")
{
    internal string AccountId { get; } = accountId;
}

/// <summary>Mobile API endpoints for the Auth area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Auth mobile endpoints (segment 2).</summary>
    private static void MapAuthEndpoints2(IEndpointRouteBuilder endpoints, int refreshDays)
    {

endpoints.MapPost("/api/v1/mobile/auth/login", async (
    MobileLoginRequest request, MobileAuthenticationService auth, MobileTokenIssuer tokens,
    MobileSessionStore sessions, MobileMfaChallengeStore mfaChallenges, TwoFactorService twoFactor,
    IDbContextFactory<AppDbContext> dbFactory,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Identifier) || string.IsNullOrWhiteSpace(request.Credential) ||
        request.Credential.Length > 256 || request.Identifier.Length > 256 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["credentials"] = ["بيانات الدخول غير مكتملة أو غير صحيحة."] });

    var matches = await auth.AuthenticateAsync(request, ct);
    if (matches.Count == 0) return Results.Problem(title: "Invalid credentials", statusCode: StatusCodes.Status401Unauthorized);

    if (matches.Any(match => string.Equals(match.Role, "superadmin", StringComparison.OrdinalIgnoreCase)))
    {
        var superAdmin = matches.Count == 1
            ? matches.Single()
            : null;
        if (superAdmin is null || !superAdmin.UsesTargetIdentity ||
            string.IsNullOrWhiteSpace(superAdmin.Uid) || string.IsNullOrWhiteSpace(superAdmin.SecurityStamp) ||
            !await auth.IsContextStillAuthorizedAsync(superAdmin, ct))
            return Results.Unauthorized();

        var platformContext = new MobileContextDto("superadmin", superAdmin.Name ?? "", null, null, null,
            superAdmin.Permissions.ToArray());
        if (await twoFactor.IsEnabledAsync(superAdmin.Uid, ct))
        {
            var challengeToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
            await mfaChallenges.CreateAsync(superAdmin, platformContext, request.DeviceId, challengeToken,
                DateTimeOffset.UtcNow.AddMinutes(5), ct);
            return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, platformContext,
                [platformContext], RequiresContextSelection: false, RequiresMfa: true, MfaChallengeToken: challengeToken));
        }

        var platformTokens = tokens.Create(superAdmin, platformContext);
        await sessions.CreateAsync(superAdmin, platformContext, request.DeviceId, platformTokens.RefreshToken,
            DateTimeOffset.UtcNow.AddDays(refreshDays), ct);
        return Results.Ok(new MobileLoginResponse(platformTokens.AccessToken, platformTokens.RefreshToken,
            platformTokens.ExpiresAtUtc, platformContext, [platformContext]));
    }

    var candidates = matches.SelectMany(match => ToContexts(match).Select(context => (Auth: match, Context: context)));
    if (!string.IsNullOrWhiteSpace(request.BuildingId))
        candidates = candidates.Where(x => string.Equals(x.Context.BuildingId, request.BuildingId, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(request.ApartmentId))
        candidates = candidates.Where(x => string.Equals(x.Context.ApartmentId, request.ApartmentId, StringComparison.OrdinalIgnoreCase));
    if (!string.IsNullOrWhiteSpace(request.AccountContextId))
        candidates = candidates.Where(x => string.Equals(x.Auth.Uid, request.AccountContextId, StringComparison.OrdinalIgnoreCase));
    var available = candidates.ToArray();
    if (available.Length == 0) return Results.Problem(title: "Context unavailable", statusCode: StatusCodes.Status403Forbidden);

    // Enrich only already-authorized contexts with friendly building/apartment labels.
    var selectedBuildingIds = available.Select(x => x.Context.BuildingId)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
    var selectedApartmentIds = available.Select(x => x.Context.ApartmentId)
        .Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.Ordinal).ToArray();
    await using (var contextDb = await dbFactory.CreateDbContextAsync(ct))
    {
        var buildingDetails = await contextDb.Buildings.AsNoTracking()
            .Where(x => selectedBuildingIds.Contains(x.Id))
            .Select(x => new { x.Id, x.Name, x.BuildingNumber }).ToDictionaryAsync(x => x.Id, ct);
        var apartmentDetails = await contextDb.Apartments.AsNoTracking()
            .Where(x => selectedBuildingIds.Contains(x.BuildingId) && selectedApartmentIds.Contains(x.Id))
            .Select(x => new { x.BuildingId, x.Id, x.Number, x.Label }).ToListAsync(ct);
        available = available.Select(item =>
        {
            buildingDetails.TryGetValue(item.Context.BuildingId ?? "", out var buildingInfo);
            var apartmentInfo = apartmentDetails.FirstOrDefault(x =>
                x.BuildingId == item.Context.BuildingId && x.Id == item.Context.ApartmentId);
            return (item.Auth, Context: item.Context with
            {
                BuildingName = buildingInfo?.Name,
                BuildingNumber = buildingInfo?.BuildingNumber,
                ApartmentNumber = apartmentInfo?.Number,
                ApartmentLabel = apartmentInfo?.Label
            });
        }).ToArray();
    }

    if (available.Length != 1)
    {
        var contexts = available.Select(x => x.Context).Distinct().ToArray();
        return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, contexts[0], contexts, true));
    }

    var (identity, selected) = available[0];
    if (string.IsNullOrWhiteSpace(selected.BuildingId) ||
        (selected.Role == "resident" && string.IsNullOrWhiteSpace(selected.ApartmentId)))
        return Results.Problem(title: "Context incomplete", statusCode: StatusCodes.Status403Forbidden);

    identity.BuildingIds = selected.BuildingId is null ? [] : [selected.BuildingId];
    identity.ApartmentId = selected.ApartmentId;
    var tenant = await auth.ResolveTenantAsync(identity, ct);
    if (!tenant.Valid) return Results.Problem(title: "Context unavailable", statusCode: StatusCodes.Status403Forbidden);
    identity.TenantId = tenant.TenantId;
    selected = selected with { TenantId = tenant.TenantId };

    if (!identity.UsesTargetIdentity || string.IsNullOrWhiteSpace(identity.SecurityStamp) || string.IsNullOrWhiteSpace(identity.Uid))
        return Results.Problem(title: "Identity validation failed", statusCode: StatusCodes.Status403Forbidden);

    if ((identity.Role is "admin" or "building-admin") && await twoFactor.IsEnabledAsync(identity.Uid, ct))
    {
        var challengeToken = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        await mfaChallenges.CreateAsync(identity, selected, request.DeviceId, challengeToken,
            DateTimeOffset.UtcNow.AddMinutes(5), ct);
        return Results.Ok(new MobileLoginResponse("", "", DateTimeOffset.MinValue, selected,
            [selected], RequiresContextSelection: false, RequiresMfa: true, MfaChallengeToken: challengeToken));
    }

    var pair = tokens.Create(identity, selected);
    await sessions.CreateAsync(identity, selected, request.DeviceId, pair.RefreshToken,
        DateTimeOffset.UtcNow.AddDays(refreshDays), ct);
    return Results.Ok(new MobileLoginResponse(pair.AccessToken, pair.RefreshToken, pair.ExpiresAtUtc, selected, [selected]));
}).RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/auth/mfa/verify", async (
    MobileMfaVerifyRequest request, MobileMfaChallengeStore challenges, TwoFactorService twoFactor,
    MobileAuthenticationService auth, MobileTokenIssuer tokens, MobileSessionStore sessions,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.ChallengeToken) || request.ChallengeToken.Length > 512 ||
        string.IsNullOrWhiteSpace(request.Code) || request.Code.Length > 32 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.Unauthorized();

    var challenge = await challenges.GetAndIncrementAttemptAsync(
        request.ChallengeToken, request.DeviceId, DateTimeOffset.UtcNow, ct);
    if (challenge is null || challenge.Role is not ("admin" or "building-admin" or "superadmin"))
        return Results.Unauthorized();

    var identity = challenge.ToAuthResult();
    if (!await auth.IsContextStillAuthorizedAsync(identity, ct))
    {
        await challenges.ConsumeAsync(challenge.ChallengeId, ct);
        return Results.Unauthorized();
    }
    var tenant = await auth.ResolveTenantAsync(identity, ct);
    if (!tenant.Valid || tenant.TenantId != challenge.TenantId)
    {
        await challenges.ConsumeAsync(challenge.ChallengeId, ct);
        return Results.Unauthorized();
    }

    if (!await twoFactor.VerifyAndConsumeAsync(identity.Uid!, request.Code.Trim(), ct))
        return Results.Unauthorized();

    if (!await auth.IsContextStillAuthorizedAsync(identity, ct) ||
        !await challenges.ConsumeAsync(challenge.ChallengeId, ct))
        return Results.Unauthorized();
    var tenantAfterMfa = await auth.ResolveTenantAsync(identity, ct);
    if (!tenantAfterMfa.Valid || tenantAfterMfa.TenantId != challenge.TenantId)
        return Results.Unauthorized();

    var context = challenge.ToContext();
    var mfaVerifiedAt = DateTimeOffset.UtcNow;
    var pair = tokens.Create(identity, context, mfaVerifiedAt);
    await sessions.CreateAsync(identity, context, request.DeviceId, pair.RefreshToken,
        DateTimeOffset.UtcNow.AddDays(refreshDays), ct, mfaVerifiedAt);
    return Results.Ok(new MobileLoginResponse(pair.AccessToken, pair.RefreshToken,
        pair.ExpiresAtUtc, context, [context]));
}).RequireRateLimiting("mobile-login");

endpoints.MapPost("/api/v1/mobile/auth/refresh", async (
    MobileRefreshRequest request, MobileSessionStore sessions, MobileTokenIssuer tokens,
    MobileAuthenticationService auth, CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.RefreshToken) || request.RefreshToken.Length > 512 ||
        string.IsNullOrWhiteSpace(request.DeviceId) || request.DeviceId.Length is < 16 or > 200)
        return Results.Unauthorized();

    try
    {
        var rotated = await sessions.RotateAtomicAsync(request.RefreshToken, request.DeviceId, DateTimeOffset.UtcNow,
            async (session, rotationCt) =>
            {
                var principalData = session.ToAuthResult();
                if (!await auth.IsContextStillAuthorizedAsync(principalData, rotationCt) ||
                    await auth.ResolveTenantAsync(principalData, rotationCt) is not { Valid: true } tenant ||
                    tenant.TenantId != session.TenantId)
                    throw new SessionReauthorizationFailedException(session.AccountId);

                var context = ToContext(principalData, session.BuildingId, session.ApartmentId);
                var pair = tokens.Create(principalData, context, session.MfaVerifiedAtUtc);
                return (pair, pair.RefreshToken, DateTimeOffset.UtcNow.AddDays(refreshDays));
            }, ct);
        if (rotated is null) return Results.Unauthorized();
        var pair = rotated.Value.Issued;
        return Results.Ok(new MobileRefreshResponse(pair.AccessToken, pair.RefreshToken, pair.ExpiresAtUtc));
    }
    catch (SessionReauthorizationFailedException ex)
    {
        await sessions.RevokeAccountAsync(ex.AccountId, ct);
        return Results.Unauthorized();
    }
}).RequireRateLimiting("mobile-refresh");

endpoints.MapPost("/api/v1/mobile/auth/logout", async (MobileLogoutRequest request, MobileSessionStore sessions, CancellationToken ct) =>
{
    if (!string.IsNullOrWhiteSpace(request.RefreshToken)) await sessions.RevokeAsync(request.RefreshToken, ct);
    return Results.NoContent();
});

endpoints.MapGet("/api/v1/mobile/me", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    IDbContextFactory<AppDbContext> dbFactory, CancellationToken ct) =>
{
    if (!await access.IsCurrentContextValidAsync(user, ct)) return Results.Unauthorized();
    var mustChangePin = false;
    if (Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
    {
        await using var db = await dbFactory.CreateDbContextAsync(ct);
        mustChangePin = await db.UserAccounts.AsNoTracking()
            .Where(account => account.AccountId == accountId)
            .Select(account => account.MustChangePin)
            .SingleOrDefaultAsync(ct);
    }
    return Results.Ok(new MobileMeResponse(
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "", user.Identity?.Name ?? "",
        user.FindFirstValue(ClaimTypes.Role) ?? "", user.FindFirstValue("building_id"),
        user.FindFirstValue("apartment_id"),
        Guid.TryParse(user.FindFirstValue("tenant_id"), out var tenantId) ? tenantId : null,
        user.FindAll("perm").Select(x => x.Value).ToArray(),
        MustChangePin: mustChangePin));
}).RequireAuthorization("MobileBearer");
    }
}
