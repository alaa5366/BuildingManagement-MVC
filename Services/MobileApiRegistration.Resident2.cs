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


/// <summary>Mobile API endpoints for the Resident area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Resident mobile endpoints (segment 26).</summary>
    private static void MapResidentEndpoints26(IEndpointRouteBuilder endpoints)
    {



        endpoints.MapPost("/api/v1/mobile/resident/phone-correction", async (
            MobilePhoneCorrectionSubmitRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] IDbContextFactory<AppDbContext> factory,
            [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "resident", StringComparison.OrdinalIgnoreCase) ||
                user.HasClaim("impersonated", "true") ||
                !await access.IsCurrentContextValidAsync(user, ct))
                return Results.Forbid();
            var accountText = user.FindFirstValue(ClaimTypes.NameIdentifier);
            var buildingId = user.FindFirstValue("building_id");
            var apartmentId = user.FindFirstValue("apartment_id");
            if (!Guid.TryParse(accountText, out var accountId) ||
                string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(apartmentId))
                return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.RequestedPhone) || request.RequestedPhone.Length > 32)
                return Results.BadRequest(new { error = "invalid_requested_phone" });

            await using var db = await factory.CreateDbContextAsync(ct);
            var account = await db.UserAccounts.AsNoTracking()
                .SingleOrDefaultAsync(item => item.AccountId == accountId, ct);
            if (account is null) return Results.NotFound();
            var person = await db.Persons.AsNoTracking()
                .SingleOrDefaultAsync(item => item.PersonId == account.PersonId && !item.IsArchived, ct);
            if (person is null || string.IsNullOrWhiteSpace(person.PrimaryPhone))
                return Results.Conflict(new { error = "registered_phone_unavailable" });

            var submitted = await corrections.SubmitAsync(person.PersonId, person.PrimaryPhone, request.RequestedPhone,
                buildingId, apartmentId);
            return submitted ? Results.Accepted(value: new { submitted = true, reviewRequired = true })
                : Results.Conflict(new { error = "phone_correction_request_rejected" });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

        endpoints.MapGet("/api/v1/mobile/admin/phone-corrections", async (
            ClaimsPrincipal user, MobileRequestAuthorizer access,
            [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role);
            if (user.HasClaim("impersonated", "true")) return Results.Forbid();
            if (string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase))
            {
                if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
                return Results.Ok(await corrections.GetPendingAsync(null, true));
            }
            if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
                !await access.IsCurrentContextValidAsync(user, ct) ||
                !await access.HasFeatureAsync(user, "resident_management", ct) ||
                !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct))
                return Results.Forbid();
            var buildingId = user.FindFirstValue("building_id");
            if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            return Results.Ok(await corrections.GetPendingAsync(buildingId, false));
        }).RequireAuthorization("MobileBearer");

        endpoints.MapPost("/api/v1/mobile/admin/phone-corrections/{requestId:guid}/review", async (
            Guid requestId, MobilePhoneCorrectionReviewRequest request, ClaimsPrincipal user,
            MobileRequestAuthorizer access, [FromServices] PersonPhoneCorrectionService corrections, CancellationToken ct) =>
        {
            var role = user.FindFirstValue(ClaimTypes.Role);
            if (user.HasClaim("impersonated", "true")) return Results.Forbid();
            var superAdmin = string.Equals(role, "superadmin", StringComparison.OrdinalIgnoreCase);
            string? buildingId = null;
            if (superAdmin)
            {
                if (!await access.CanAccessSystemAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
            }
            else
            {
                if (!string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase) ||
                    !await access.IsCurrentContextValidAsync(user, ct) ||
                    !await access.HasFeatureAsync(user, "resident_management", ct) ||
                    !await access.CanAccessAsync(user, AdminPermissions.ManageResidents, ct))
                    return Results.Forbid();
                buildingId = user.FindFirstValue("building_id");
                if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
            }
            var actor = user.FindFirstValue(ClaimTypes.NameIdentifier);
            if (string.IsNullOrWhiteSpace(actor)) return Results.Forbid();
            if (string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500)
                return Results.BadRequest(new { error = "review_reason_required" });
            var reviewed = await corrections.ReviewAsync(requestId, actor, request.Approve,
                request.Reason, superAdmin, buildingId);
            return reviewed ? Results.Ok(new { reviewed = true })
                : Results.Conflict(new { error = "phone_correction_review_rejected" });
        }).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");
    }
}
