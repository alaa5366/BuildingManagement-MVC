using System.Security.Claims;
using BuildingManagementMvc.Data;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Controllers;

/// <summary>Tenant membership management for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Adds or reactivates an existing canonical account as a tenant member.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddMember(Guid tenantId, Guid accountId, TenantMembershipRole role, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.AddOrReactivateAsync(actorId, tenantId, accountId, role, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Tenant membership added or reactivated. Existing building/apartment roles were not changed."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    /// <summary>Changes one tenant membership role without modifying its building-scoped roles.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMemberRole(Guid tenantId, Guid membershipId, TenantMembershipRole role, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.UpdateRoleAsync(actorId, membershipId, role, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? "Tenant membership role updated. Building/apartment roles remain unchanged."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    /// <summary>Suspends or revokes one tenant membership; the last active Owner is protected.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SetMemberStatus(Guid tenantId, Guid membershipId, TenantMembershipStatus status, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(CurrentActorId, out var actorId)) return Forbid();
        var result = await _memberships.SetStatusAsync(actorId, membershipId, status, cancellationToken);
        TempData[result.Success ? "Success" : "Error"] = result.Success
            ? $"Tenant membership status changed to {status}."
            : MembershipError(result.Error);
        return RedirectToAction(nameof(Details), new { id = tenantId });
    }

    private static string MembershipError(string? error) => error switch
    {
        "PlatformSuperAdminRequired" => "Only a platform SuperAdmin can manage tenant memberships.",
        "TenantUnavailable" => "The tenant is not active.",
        "AccountUnavailable" => "Select an active canonical account with a valid phone number and PIN credential.",
        "MembershipAlreadyActive" => "This account is already an active member of the tenant.",
        "MembershipNotFound" => "The tenant membership was not found.",
        "LastActiveOwnerRequired" => "A tenant must retain at least one active Owner.",
        "InvalidMembershipRole" => "The selected tenant membership role is invalid.",
        "InvalidMembershipStatus" => "Only Suspended or Revoked membership states can be set here.",
        _ => "The tenant membership change could not be saved."
    };
}
