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

/// <summary>Demo request handling for <see cref="SaasPlatformController"/>.</summary>
public partial class SaasPlatformController
{
    /// <summary>Lists customer demo requests for platform review.</summary>
    [HttpGet]
    public async Task<IActionResult> DemoRequests(DemoRequestStatus? status, CancellationToken cancellationToken)
    {
        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var query = db.DemoRequests.AsNoTracking();
        if (status.HasValue && Enum.IsDefined(status.Value))
            query = query.Where(item => item.Status == status.Value);

        var statusCounts = await db.DemoRequests.AsNoTracking()
            .GroupBy(item => item.Status)
            .Select(group => new { Status = group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Status, item => item.Count, cancellationToken);

        var requests = await query
            .OrderBy(item => item.Status)
            .ThenByDescending(item => item.SubmittedAtUtc)
            .Take(250)
            .Select(item => new DemoRequestAdminItemVm
            {
                DemoRequestId = item.DemoRequestId,
                Name = item.Name,
                Organization = item.Organization,
                Email = item.Email,
                Phone = item.Phone,
                BuildingCountRange = item.BuildingCountRange,
                Message = item.Message,
                Status = item.Status,
                SubmittedAtUtc = item.SubmittedAtUtc,
                RowVersion = item.RowVersion
            }).ToListAsync(cancellationToken);

        return View(new DemoRequestAdminIndexVm { StatusFilter = status, StatusCounts = statusCounts, Requests = requests });
    }

    /// <summary>Updates the review state of one demo request without deleting its original submission.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateDemoRequestStatus(Guid id, DemoRequestStatus status, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(status))
        {
            TempData["Error"] = "The selected demo request status is invalid.";
            return RedirectToAction(nameof(DemoRequests));
        }

        await using var db = await _dbFactory.CreateDbContextAsync(cancellationToken);
        var request = await db.DemoRequests.SingleOrDefaultAsync(item => item.DemoRequestId == id, cancellationToken);
        if (request is null) return NotFound();

        request.Status = status;
        request.UpdatedAtUtc = DateTime.UtcNow;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            TempData["Error"] = "This request changed while you were reviewing it. Reload the list and try again.";
            return RedirectToAction(nameof(DemoRequests));
        }

        await _audit.LogAsync("saas.demo-request.status-updated", userId: CurrentActorId, userRole: "superadmin",
            metadata: new { request.DemoRequestId, Status = request.Status.ToString() });
        TempData["Success"] = "Demo request status updated.";
        return RedirectToAction(nameof(DemoRequests));
    }

}
