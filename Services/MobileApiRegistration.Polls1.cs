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


/// <summary>Mobile API endpoints for the Polls area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Polls mobile endpoints (segment 21).</summary>
    private static void MapPollsEndpoints21(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/polls", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct))
        return Results.Forbid();
    var resident = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase);
    if (!resident && !string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    if (!resident && !await access.CanAccessAsync(user, "polls.manage", ct)) return Results.Forbid();
    var apartmentId = resident ? user.FindFirstValue("apartment_id") : null;
    if (resident && (string.IsNullOrWhiteSpace(apartmentId) ||
        !await polls.IsActiveApartmentAsync(buildingId, apartmentId, ct))) return Results.Forbid();
    var page = await polls.GetPageAsync(buildingId, 1, 100, activeOnly: resident,
        cancellationToken: ct, subjectReference: apartmentId);
    return Results.Ok(new MobilePollsResponse(page.Items.Select(p => new MobilePollDto(
        p.Id, p.Question, p.Description, p.Options.Select(o => new MobilePollOptionDto(o.Id, o.Text, o.VoteCount)).ToArray(),
        p.CreatedAt, p.Deadline, p.Closed, p.TotalVotes, p.HasVoted)).ToArray(),
        page.TotalItems, page.CurrentPage, page.PageSize));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/polls/{id}/vote", async (
    string id, MobilePollVoteRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var apartmentId = user.FindFirstValue("apartment_id");
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId) ||
        !await access.HasFeatureAsync(user, "polls", ct) ||
        !await polls.IsActiveApartmentAsync(buildingId, apartmentId, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.OptionId) || request.OptionId.Length > 64)
        return Results.BadRequest();
    var voted = await polls.VoteAsync(buildingId, id, apartmentId, request.OptionId, ct);
    return voted ? Results.Ok(new { pollId = id, hasVoted = true }) :
        Results.Conflict(new { error = "The poll is closed, unavailable, or this apartment has already voted." });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/polls", async (
    MobilePollCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct)) return Results.Forbid();
    if (request.Options is null || request.Options.Count is < 2 or > 20)
        return Results.BadRequest(new { error = "A poll requires between 2 and 20 options." });
    try
    {
        var created = await polls.CreateAsync(buildingId, request.Question, request.Description,
            request.Options, request.Deadline, user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin", ct);
        return Results.Ok(new MobilePollDto(created.Id, created.Question, created.Description,
            created.Options.Select(o => new MobilePollOptionDto(o.Id, o.Text, o.VoteCount)).ToArray(),
            created.CreatedAt, created.Deadline, created.Closed, created.TotalVotes, created.HasVoted));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["poll"] = [ex.Message] }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/polls/{id}/status", async (
    string id, MobilePollStatusRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return Results.BadRequest();
    var updated = await polls.SetClosedAsync(buildingId, id, request.Closed, ct);
    return updated ? Results.Ok(new { pollId = id, closed = request.Closed }) : Results.NotFound();
}).RequireAuthorization("MobileBearer");
endpoints.MapDelete("/api/v1/mobile/polls/{id}", async (
    string id, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetPollsService polls, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.HasFeatureAsync(user, "polls", ct) ||
        !await access.CanAccessAsync(user, "polls.manage", ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80) return Results.BadRequest();
    if (await polls.GetAsync(buildingId, id, ct) is null) return Results.NotFound();
    var deleted = await polls.DeleteAsync(buildingId, id, ct);
    return deleted
        ? Results.Ok(new { pollId = id, deleted = true })
        : Results.Conflict(new { error = "A poll cannot be deleted after voting or lifecycle activity." });
}).RequireAuthorization("MobileBearer");
    }
}
