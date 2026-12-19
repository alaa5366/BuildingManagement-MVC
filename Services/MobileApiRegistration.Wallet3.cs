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


/// <summary>Mobile API endpoints for the Wallet area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Wallet mobile endpoints (segment 22).</summary>
    private static void MapWalletEndpoints22(IEndpointRouteBuilder endpoints)
    {

endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/cancel", async (
    Guid id, MobileDepositCancelRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.cancel", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        return Results.BadRequest(new { error = "A cancellation reason of 1 to 500 characters is required." });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var cancelled = await deposits.CancelAsync(id, actorId.Value, request.Reason, ct);
        return cancelled ? Results.Ok(new { depositId = id, status = "cancelled" }) : Results.NotFound();
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/reverse", async (
    Guid id, MobileDepositReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.reverse", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
        return Results.BadRequest(new { error = "A reversal reason of 1 to 500 characters is required." });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await deposits.ReverseConfirmedAsync(id, actorId.Value, request.Reason, ct);
        return reversalId is null ? Results.NotFound() :
            Results.Ok(new MobileDepositReverseResponse(id.ToString("D"), reversalId.Value.ToString("D"), "reversed"));
    }
    catch (ArgumentException ex) { return Results.BadRequest(new { error = ex.Message }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");
endpoints.MapPost("/api/v1/mobile/deposits/{id:guid}/confirm", async (
    Guid id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetDepositWorkflowService deposits, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct) ||
        !await access.CanAccessAsync(user, "deposit.confirm", ct))
        return Results.Forbid();
    if (!await wallet.DepositBelongsToBuildingAsync(buildingId, id, ct)) return Results.NotFound();
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var ledgerId = await deposits.ConfirmAsync(id, actorId.Value,
            user.FindFirstValue(ClaimTypes.NameIdentifier), ct);
        return ledgerId is null ? Results.NotFound() :
            Results.Ok(new MobileDepositConfirmResponse(id.ToString("D"), ledgerId.Value.ToString("D"), "confirmed"));
    }
    catch (InvalidOperationException ex)
    {
        return Results.Conflict(new { error = ex.Message });
    }
}).RequireAuthorization("MobileBearer");
    }
}
