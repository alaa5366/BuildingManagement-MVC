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


/// <summary>Mobile API endpoints for the Accounts area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Accounts mobile endpoints (segment 7).</summary>
    private static void MapAccountsEndpoints7(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/superadmin/accounts", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, HttpResponse response,
    string? search, string? role, string? status, int page, int pageSize, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    response.Headers["Referrer-Policy"] = "no-referrer";
    search = string.IsNullOrWhiteSpace(search) ? null : search.Trim()[..Math.Min(search.Trim().Length, 128)];
    role = role is "resident" or "admin" or "building-admin" or "superadmin" ? role : null;
    status = status is "active" or "inactive" ? status : null;
    var result = await accounts.GetPageAsync(search, role, status, page, pageSize, ct);
    var items = result.Rows.Select(row => new MobileSuperAdminAccountDto(
        row.AccountId, row.PersonId, row.Name, row.Phone, row.Email, row.Roles,
        row.RoleContexts, row.AccountStatus, row.StatusLabel, row.MustChangePin,
        row.IsArchived, row.IsDuplicatePhone, row.ActiveRoleCount, row.CanManagePin,
        row.RequiresIdentityVerificationForPin, row.CanChangeStatus, row.LastLoginAtUtc)).ToArray();
    return Results.Ok(new MobileSuperAdminAccountsResponse(items, result.Total, result.Page,
        result.PageSize, result.TotalPages, result.TotalAccounts, result.ActiveAccounts,
        result.InactiveAccounts, result.DuplicatePhoneAccounts, result.AccountsWithoutActiveRole));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/accounts/{accountId:guid}/status", async (
    Guid accountId, MobileAccountStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    var result = await accounts.SetManagedAccountStatusAsync(accountId, request.Activate,
        actorId, request.IdentityVerified, ct);
    return Results.Ok(new MobileAccountMutationResponse(result.Success, result.Message));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/accounts/{accountId:guid}/reset-pin", async (
    Guid accountId, MobileAccountPinResetRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AccountManagementService accounts, [FromServices] IPasswordHasher hasher,
    HttpResponse response, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    var result = await accounts.ResetManagedAccountPinAsync(accountId, actorId, hasher,
        request.IdentityVerified, ct);
    if (!result.Success) return Results.Ok(new MobileAccountMutationResponse(false, result.Message));
    if (string.IsNullOrWhiteSpace(result.TemporaryPin)) return Results.Problem(statusCode: 500);
    response.Headers.CacheControl = "private, no-store, no-cache, max-age=0";
    response.Headers.Pragma = "no-cache";
    response.Headers["Referrer-Policy"] = "no-referrer";
    return Results.Ok(new MobileAccountMutationResponse(true, result.Message, result.TemporaryPin));
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapGet("/api/v1/mobile/superadmin/admins", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, [FromServices] AdminManagementService admins,
    string? buildingId, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var rows = await admins.GetAdminsAsync(string.IsNullOrWhiteSpace(buildingId) ? null : buildingId.Trim());
    var items = rows.Select(row => new MobileManagedAdminDto(row.Uid, row.Name, row.Phone,
        row.BuildingIds, row.IsActive, row.Permissions, row.CreatedAt)).ToArray();
    return Results.Ok(new MobileManagedAdminsResponse(items, items.Length));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/admins", async (
    MobileManagedAdminCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 160 ||
        string.IsNullOrWhiteSpace(request.Phone) || string.IsNullOrWhiteSpace(request.BuildingId) ||
        (!request.LinkExistingResident && !ValidMobileAdminPin(request.Pin)) ||
        request.Permissions is null || request.Permissions.Any(permission => !AdminPermissions.All.Contains(permission, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "invalid_admin_data" });
    try
    {
        var id = await admins.CreateAdminAsync(request.Name, request.Phone, request.BuildingId,
            request.Pin ?? "", request.Permissions.ToList(), actorId, request.LinkExistingResident);
        return Results.Created($"/api/v1/mobile/superadmin/admins/{id}", new MobileManagedAdminMutationResponse(true, "تم إنشاء حساب المسؤول.", id));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest(new { error = "invalid_admin_data" });
    }
    catch (InvalidOperationException)
    {
        return Results.Conflict(new { error = "admin_creation_conflict" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/superadmin/admins/{accountId:guid}", async (
    Guid accountId, MobileManagedAdminUpdateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length is < 2 or > 160 ||
        string.IsNullOrWhiteSpace(request.Phone) || request.Permissions is null ||
        request.Permissions.Any(permission => !AdminPermissions.All.Contains(permission, StringComparer.Ordinal)))
        return Results.BadRequest(new { error = "invalid_admin_data" });
    try
    {
        await admins.UpdateAdminAsync(accountId.ToString("D"), request.Name, request.Phone,
            request.Permissions.ToList(), request.IsActive, actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, "تم تحديث بيانات وصلاحيات المسؤول.", accountId.ToString("D")));
    }
    catch (ArgumentException)
    {
        return Results.BadRequest(new { error = "invalid_admin_data" });
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/superadmin/admins/{accountId:guid}/status", async (
    Guid accountId, MobileManagedAdminStatusRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    try
    {
        if (request.Activate) await admins.ActivateAsync(accountId.ToString("D"), actorId);
        else await admins.DeactivateAsync(accountId.ToString("D"), actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, request.Activate ? "تم تفعيل المسؤول." : "تم إيقاف المسؤول.", accountId.ToString("D")));
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/superadmin/admins/{accountId:guid}/change-pin", async (
    Guid accountId, MobileManagedAdminPinRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    if (!ValidMobileAdminPin(request.NewPin)) return Results.BadRequest(new { error = "invalid_pin" });
    try
    {
        await admins.ChangePinAsync(accountId.ToString("D"), request.NewPin, actorId);
        return Results.Ok(new MobileManagedAdminMutationResponse(true, "تم تغيير PIN المسؤول.", accountId.ToString("D")));
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer").RequireRateLimiting("mobile-login");

endpoints.MapDelete("/api/v1/mobile/superadmin/admins/{accountId:guid}", async (
    Guid accountId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true") ||
        !await access.CanAccessSystemAsync(user, AdminPermissions.ManageAdmins, ct)) return Results.Forbid();
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(actorId)) return Results.Forbid();
    try
    {
        await admins.DeleteAsync(accountId.ToString("D"), actorId);
        return Results.NoContent();
    }
    catch (InvalidOperationException)
    {
        return Results.NotFound(new { error = "admin_not_found" });
    }
}).RequireAuthorization("MobileBearer");
    }
}
