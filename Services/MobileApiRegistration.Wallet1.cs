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
    /// <summary>Maps the Wallet mobile endpoints (segment 19).</summary>
    private static void MapWalletEndpoints19(IEndpointRouteBuilder endpoints)
    {

endpoints.MapGet("/api/v1/mobile/wallet", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet,
    CancellationToken ct, string? fromMonth = null, string? toMonth = null,
    string? type = null, string? status = null, int page = 1, int pageSize = 20) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();

    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (string.IsNullOrWhiteSpace(apartmentId)) return Results.Forbid();
        if (!ValidWalletMonth(fromMonth) || !ValidWalletMonth(toMonth) ||
            (fromMonth is not null && toMonth is not null && string.CompareOrdinal(fromMonth, toMonth) > 0))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["month"] = ["الفترة يجب أن تكون بصيغة YYYY-MM وبترتيب صحيح."] });
        var allowedTypes = new[] { "deposit", "expense", "revenue", "adjustment", "carry_over", "monthly_fee_due" };
        var allowedStatuses = new[] { "confirmed", "pending", "cancelled", "reversed" };
        type = string.IsNullOrWhiteSpace(type) ? null : type.Trim().ToLowerInvariant();
        status = string.IsNullOrWhiteSpace(status) ? null : status.Trim().ToLowerInvariant();
        if ((type is not null && !allowedTypes.Contains(type, StringComparer.Ordinal)) ||
            (status is not null && !allowedStatuses.Contains(status, StringComparer.Ordinal)))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["filter"] = ["نوع الحركة أو الحالة غير مدعوم."] });
        page = Math.Clamp(page <= 0 ? 1 : page, 1, 10000);
        pageSize = Math.Clamp(pageSize <= 0 ? 20 : pageSize, 1, 100);
        var snapshot = await wallet.GetApartmentAsync(buildingId, apartmentId, fromMonth, toMonth, cancellationToken: ct);
        var filtered = snapshot.Transactions.AsEnumerable();
        if (type is not null) filtered = filtered.Where(x => string.Equals(x.Type, type, StringComparison.OrdinalIgnoreCase));
        if (status is not null) filtered = filtered.Where(x => string.Equals(x.Status, status, StringComparison.OrdinalIgnoreCase));
        var total = filtered.Count();
        var transactions = filtered.Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new MobileWalletTransactionDto(x.Id, x.Type, x.Status, x.Amount, x.Note, x.CreatedAt)).ToArray();
        return Results.Ok(new MobileResidentWalletResponse(snapshot.Balance, transactions,
            snapshot.PendingDeposits.Select(x => new MobileWalletPendingDepositDto(
                x.Id, x.Number, x.Amount, x.Note, x.Status, x.CreatedAt)).ToArray(),
            page, pageSize, total, page * pageSize < total));
    }

    if (string.Equals(role, "admin", StringComparison.OrdinalIgnoreCase))
    {
        if (!await access.CanAccessAsync(user, "wallet.read", ct)) return Results.Forbid();
        var months = await wallet.GetFinancialPeriodKeysAsync(buildingId, ct);
        var month = months.LastOrDefault() ?? DateTime.UtcNow.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var snapshot = await wallet.GetAdminSnapshotAsync(buildingId, month, ct);
        var totals = snapshot.Totals;
        return Results.Ok(new MobileAdminWalletResponse(month, totals.TotalWallet,
            totals.Collected, totals.Expenses, totals.Revenues, totals.OpenCount,
            totals.ClosedCount, snapshot.Balances.Count));
    }

    return Results.Forbid();
}).RequireAuthorization("MobileBearer");
    }
}
