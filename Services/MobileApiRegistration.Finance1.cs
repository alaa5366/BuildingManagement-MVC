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


/// <summary>Mobile API endpoints for the Finance area.</summary>
public static partial class MobileApiRegistration
{
    /// <summary>Maps the Finance mobile endpoints (segment 23).</summary>
    private static void MapFinanceEndpoints23(IEndpointRouteBuilder endpoints)
    {
endpoints.MapGet("/api/v1/mobile/finance/expenses", async (
    string? month, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetWalletReadService wallet, TargetFinanceReadService finance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.read", ct)) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : month.Trim();
    if (monthKey.Length != 7 || !DateOnly.TryParseExact(monthKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return Results.BadRequest(new { error = "invalid_month" });
    var snapshot = await finance.GetMonthAsync(buildingId, monthKey, "expense", ct);
    return Results.Ok(new { month = monthKey, items = snapshot.Expenses, categories = snapshot.Categories, total = snapshot.Total });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/expenses", async (
    MobileFinanceRecordCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.post", ct)) return Results.Forbid();
    if (!Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_command_id" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(request.Month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : request.Month.Trim();
    try
    {
        var id = await workflow.AddExpenseAsync(buildingId, monthKey, request.CategoryId, request.Note,
            request.Amount, request.Date, commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(id.ToString("D"), "expense", "posted", monthKey));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/expenses/{id}/reverse", async (
    string id, MobileFinanceRecordReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "expenses", ct) ||
        !await access.CanAccessAsync(user, "expense.reverse", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500 ||
        !Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_reversal_request" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await workflow.ReverseAsync(false, buildingId, id, request.Reason.Trim(), commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(reversalId.ToString("D"), "expense", "reversed", ""));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/finance/revenues", async (
    string? month, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetWalletReadService wallet, TargetFinanceReadService finance, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.read", ct)) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : month.Trim();
    if (monthKey.Length != 7 || !DateOnly.TryParseExact(monthKey + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _)) return Results.BadRequest(new { error = "invalid_month" });
    var snapshot = await finance.GetMonthAsync(buildingId, monthKey, "revenue", ct);
    return Results.Ok(new { month = monthKey, items = snapshot.Revenues, categories = snapshot.Categories, total = snapshot.Total });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/revenues", async (
    MobileFinanceRecordCreateRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities,
    TargetWalletReadService wallet, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.post", ct)) return Results.Forbid();
    if (!Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_command_id" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    var monthKey = string.IsNullOrWhiteSpace(request.Month) ? await wallet.GetCurrentPeriodKeyAsync(buildingId, cancellationToken: ct) : request.Month.Trim();
    try
    {
        var id = await workflow.AddRevenueAsync(buildingId, monthKey, request.CategoryId, request.Note,
            request.Amount, request.Date, commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(id.ToString("D"), "revenue", "posted", monthKey));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/revenues/{id}/reverse", async (
    string id, MobileFinanceRecordReverseRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    TargetExpenseRevenueWorkflowService workflow, TargetAccountIdentityResolver identities, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase)) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "revenues", ct) ||
        !await access.CanAccessAsync(user, "revenue.reverse", ct)) return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 80 || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500 ||
        !Guid.TryParse(request.CommandId, out var commandId) || commandId == Guid.Empty) return Results.BadRequest(new { error = "invalid_reversal_request" });
    var actorId = await identities.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();
    try
    {
        var reversalId = await workflow.ReverseAsync(true, buildingId, id, request.Reason.Trim(), commandId, actorId.Value, ct);
        return Results.Ok(new MobileFinanceRecordMutationResponse(reversalId.ToString("D"), "revenue", "reversed", ""));
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["finance"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/finance/categories", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, BuildingsService buildings,
    [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    return Results.Ok(new
    {
        buildingId,
        expenses = categories.GetExpenseCategories(building).Select(c => new
            { id = c.Id, name = c.Name, color = c.Color, active = c.Active, order = c.Order }),
        revenues = categories.GetRevenueCategories(building).Select(c => new
            { id = c.Id, name = c.Name, color = c.Color, active = c.Active, order = c.Order })
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/finance/categories", async (
    MobileFinanceCategoryRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100 ||
        (request.Color?.Trim().Length ?? 0) > 20) return Results.BadRequest(new { error = "invalid_category" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var created = await categories.AddAsync(building, request.IsExpense, request.Name.Trim(),
        request.Color ?? "#888888", actorId);
    return Results.Created($"/api/v1/mobile/finance/categories/{(request.IsExpense ? "expense" : "revenue")}/{created.Id}",
        new { id = created.Id, name = created.Name, color = created.Color, active = created.Active, order = created.Order });
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/finance/categories/{id}", async (
    string id, MobileFinanceCategoryRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 120 ||
        string.IsNullOrWhiteSpace(request.Name) || request.Name.Trim().Length > 100 ||
        (request.Color?.Trim().Length ?? 0) > 20) return Results.BadRequest(new { error = "invalid_category" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var updated = await categories.UpdateAsync(building, request.IsExpense, id, request.Name.Trim(),
        request.Color ?? "#888888", request.Active, actorId);
    return updated ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("MobileBearer");

endpoints.MapDelete("/api/v1/mobile/finance/categories/{id}", async (
    string id, bool isExpense, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(id) || id.Length > 120) return Results.BadRequest();
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var deletedOrDeactivated = await categories.DeleteAsync(building, isExpense, id, actorId);
    return deletedOrDeactivated ? Results.NoContent() : Results.NotFound();
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/finance/categories/order", async (
    MobileFinanceCategoryOrderRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    BuildingsService buildings, [FromServices] CategoriesService categories, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier);
    if (string.IsNullOrWhiteSpace(buildingId) || string.IsNullOrWhiteSpace(actorId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "financial_categories", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ManageCategories, ct))
        return Results.Forbid();
    if (request.Ids is null || request.Ids.Count > 200 ||
        request.Ids.Any(string.IsNullOrWhiteSpace) ||
        request.Ids.Distinct(StringComparer.Ordinal).Count() != request.Ids.Count)
        return Results.BadRequest(new { error = "invalid_category_order" });
    var building = await buildings.GetByIdAsync(buildingId);
    if (building is null) return Results.NotFound();
    var available = request.IsExpense ? categories.GetExpenseCategories(building) : categories.GetRevenueCategories(building);
    if (request.Ids.Any(id => available.All(c => !string.Equals(c.Id, id, StringComparison.Ordinal))))
        return Results.BadRequest(new { error = "category_not_in_building" });
    await categories.ReorderAsync(building, request.IsExpense, request.Ids, actorId);
    return Results.NoContent();
}).RequireAuthorization("MobileBearer");


endpoints.MapGet("/api/v1/mobile/reports/financial", async (
    string? range, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ReportsService reports, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "reports", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ViewReports, ct))
        return Results.Forbid();
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "6m" : range.Trim().ToLowerInvariant();
    if (selectedRange is not ("6m" or "12m" or "year" or "all"))
        return Results.BadRequest(new { error = "invalid_report_range" });
    var currentMonth = await reports.GetCurrentPeriodKeyAsync(buildingId, ct);
    var report = await reports.BuildReportAsync(buildingId, selectedRange, currentMonth, ct);
    return Results.Ok(new
    {
        building = new { id = report.Building.Id, name = report.Building.Name, number = report.Building.BuildingNumber },
        range = report.Range,
        summary = new
        {
            collected = report.TotalCollected, revenues = report.TotalRevenues,
            expenses = report.TotalExpenses, netBalance = report.NetBalance,
            monthlyAverage = report.AvgMonthly
        },
        monthly = report.Monthly.Select(item => new
        {
            month = item.Month, label = item.Label, collected = item.Collected,
            revenues = item.Revenues, expenses = item.Expenses,
            net = item.Collected + item.Revenues - item.Expenses
        }),
        expenseCategories = report.Categories.Select(item => new
            { name = item.Name, color = item.Color, total = item.Total }),
        wallets = report.Wallet.Select(item => new
            { apartmentId = item.ApartmentId, apartmentNumber = item.Number, owner = item.Owner, balance = item.Balance }),
        debtors = report.Debtors.Select(item => new
            { apartmentNumber = item.Apt.Number, owner = item.Apt.Owner, balance = item.Balance }),
        creditors = report.Creditors.Select(item => new { apartmentNumber = item.Apt.Number, owner = item.Apt.Owner, balance = item.Balance })
    });
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/reports/financial/export.csv", async (
    string? range, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ReportsService reports, IAuditLogger audit, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) ||
        !await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "reports", ct) ||
        !await access.CanAccessAsync(user, AdminPermissions.ViewReports, ct))
        return Results.Forbid();
    var selectedRange = string.IsNullOrWhiteSpace(range) ? "6m" : range.Trim().ToLowerInvariant();
    if (selectedRange is not ("6m" or "12m" or "year" or "all"))
        return Results.BadRequest(new { error = "invalid_report_range" });
    var currentMonth = await reports.GetCurrentPeriodKeyAsync(buildingId, ct);
    var report = await reports.BuildReportAsync(buildingId, selectedRange, currentMonth, ct);
    static string Csv(string? value)
    {
        var safe = value ?? "";
        if (safe.StartsWith('=') || safe.StartsWith('+') || safe.StartsWith('-') || safe.StartsWith('@') ||
            safe.StartsWith('\t') || safe.StartsWith('\r'))
            safe = "'" + safe;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }
    var builder = new StringBuilder();
    builder.Append('\uFEFF');
    void Row(params string[] cells) => builder.AppendLine(string.Join(",", cells.Select(Csv)));
    Row(report.Building.Name, report.Building.BuildingNumber);
    Row("Range", selectedRange);
    Row("Collected", report.TotalCollected.ToString(CultureInfo.InvariantCulture));
    Row("Revenues", report.TotalRevenues.ToString(CultureInfo.InvariantCulture));
    Row("Expenses", report.TotalExpenses.ToString(CultureInfo.InvariantCulture));
    Row("Net balance", report.NetBalance.ToString(CultureInfo.InvariantCulture));
    Row("Month", "Collected", "Revenues", "Expenses", "Net");
    foreach (var item in report.Monthly)
        Row(item.Month, item.Collected.ToString(CultureInfo.InvariantCulture),
            item.Revenues.ToString(CultureInfo.InvariantCulture), item.Expenses.ToString(CultureInfo.InvariantCulture),
            (item.Collected + item.Revenues - item.Expenses).ToString(CultureInfo.InvariantCulture));
    await audit.LogAsync("report_export", buildingId,
        userId: user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "mobile-admin",
        userRole: "admin", metadata: new { format = "CSV", range = selectedRange });
    var bytes = Encoding.UTF8.GetBytes(builder.ToString());
    return Results.File(bytes, "text/csv; charset=utf-8",
        $"report-{report.Building.BuildingNumber}-{DateTime.UtcNow:yyyy-MM-dd}.csv");
}).RequireAuthorization("MobileBearer");
    }
}
