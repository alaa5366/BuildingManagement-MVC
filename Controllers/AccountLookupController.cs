using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;

/// <summary>Provides permission-scoped, server-paged identity search for reusable account and person pickers.</summary>
[Authorize(Roles = "admin,superadmin")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AccountLookupController : Controller
{
    private readonly IdentityLookupService _lookup;

    /// <summary>Initializes a new instance of the <see cref="AccountLookupController"/> class.</summary>
    public AccountLookupController(IdentityLookupService lookup) => _lookup = lookup;

    /// <summary>Searches people or accounts with server-side paging and caller-specific access scoping.</summary>
    /// <param name="q">A name, phone, email, or identifier fragment; at least two characters are required.</param>
    /// <param name="entity">The identity entity to search: person or account.</param>
    /// <param name="role">Optional active role filter for account searches.</param>
    /// <param name="purpose">Optional eligibility context for tenant and resident-registration workflows.</param>
    /// <param name="contextId">Optional tenant identifier used by tenant membership searches.</param>
    /// <param name="page">One-based result page.</param>
    /// <param name="pageSize">Requested page size, bounded by the server.</param>
    /// <param name="cancellationToken">Cancels the database query.</param>
    /// <returns>A JSON page of matching identities.</returns>
    [HttpGet]
    public async Task<IActionResult> Search(
        string? q,
        string entity = "account",
        string? role = "all",
        string? purpose = null,
        Guid? contextId = null,
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        if (User.HasClaim("impersonated", "true")) return Forbid();

        var isSuperAdmin = User.IsInRole("superadmin");
        var buildingId = User.FindFirst("buildingId")?.Value;
        if (!isSuperAdmin && (string.IsNullOrWhiteSpace(buildingId) || !User.IsInRole("admin")))
            return Forbid();

        var result = await _lookup.SearchAsync(new IdentityLookupQuery(
            q, entity, role, purpose, contextId, page, pageSize, isSuperAdmin, buildingId), cancellationToken);

        switch (result.Outcome)
        {
            case IdentityLookupOutcome.UnsupportedEntity:
                return BadRequest(new { error = "Unsupported identity type." });
            case IdentityLookupOutcome.TenantContextRequired:
                return BadRequest(new { error = "A tenant context is required." });
        }

        if (string.Equals(entity, "person", StringComparison.OrdinalIgnoreCase))
        {
            return Json(new
            {
                items = result.Items.Select(item => new
                {
                    id = item.Id,
                    label = item.Label,
                    detail = item.Detail,
                    phone = item.Phone,
                    whatsapp = item.Whatsapp,
                    email = item.Email,
                    kind = item.Kind,
                    status = item.Status,
                    roles = item.Roles
                }),
                page = result.Page,
                hasMore = result.HasMore
            });
        }

        return Json(new
        {
            items = result.Items.Select(item => new
            {
                id = item.Id,
                label = item.Label,
                detail = item.Detail,
                kind = item.Kind,
                status = item.Status,
                roles = item.Roles
            }),
            page = result.Page,
            hasMore = result.HasMore
        });
    }
}
