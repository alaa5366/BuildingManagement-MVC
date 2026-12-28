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


// ---------- Invoices (mobile list + download) ----------

endpoints.MapGet("/api/v1/mobile/invoices", async (
    string? aptId, string? month, ClaimsPrincipal user, MobileRequestAuthorizer access,
    InvoiceService invoices, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "invoices", ct))
        return Results.Forbid();

    var targetAptId = string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase)
        ? user.FindFirstValue("apartment_id")
        : aptId;
    if (string.IsNullOrWhiteSpace(targetAptId)) return Results.BadRequest(new { error = "apartment_required" });

    var invoiceData = await invoices.GetBuildingInvoicesAsync(buildingId, targetAptId, month, ct);
    if (invoiceData is null) return Results.Ok(new MobileInvoicesPageResponse(Array.Empty<MobileInvoiceDto>(), 0m));

    return Results.Ok(new MobileInvoicesPageResponse(
        invoiceData.Select(i => new MobileInvoiceDto(
            i.InvoiceNo, i.Building?.Name ?? "", i.Building?.BuildingNumber ?? "",
            i.Apt.Number.ToString(), i.MonthLabelText, i.IssueDate,
            i.Balance, "issued", "")).ToArray(),
        invoiceData.Sum(i => i.Balance)));
}).RequireAuthorization("MobileBearer");

endpoints.MapGet("/api/v1/mobile/invoices/{invoiceNo}/download", async (
    string invoiceNo, ClaimsPrincipal user, MobileRequestAuthorizer access,
    InvoiceService invoices, InvoicePdfService pdf, QrSecurityService qrSecurity,
    IConfiguration config, IWebHostEnvironment environment, CancellationToken ct) =>
{
    var role = user.FindFirstValue(ClaimTypes.Role) ?? "";
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "invoices", ct))
        return Results.Forbid();

    var invoice = await invoices.GetIssuedInvoiceSnapshotAsync(invoiceNo, ct);
    if (invoice is null) return Results.NotFound();

    // Residents can only download their own apartment's invoices
    if (string.Equals(role, "resident", StringComparison.OrdinalIgnoreCase))
    {
        var apartmentId = user.FindFirstValue("apartment_id");
        if (!string.Equals(apartmentId, invoice.Apt?.Id, StringComparison.OrdinalIgnoreCase))
            return Results.Forbid();
    }

    var webBaseUrl = config["MobileApi:WebBaseUrl"];
    if (string.IsNullOrWhiteSpace(webBaseUrl) ||
        !Uri.TryCreate(webBaseUrl, UriKind.Absolute, out var webBaseUri) ||
        (webBaseUri.Scheme != Uri.UriSchemeHttps && !(environment.IsDevelopment() && webBaseUri.Scheme == Uri.UriSchemeHttp)))
        return Results.Problem("A valid HTTPS public web base URL is required outside Development.", statusCode: 503);

    var signature = qrSecurity.SignInvoiceVerification(invoice.InvoiceNo);
    var qrPayload = $"{webBaseUri.ToString().TrimEnd('/')}/Invoice/Verify?invoiceNo={Uri.EscapeDataString(invoice.InvoiceNo)}&signature={Uri.EscapeDataString(signature)}";

    var bytes = pdf.Generate(invoice);
    return Results.File(bytes, "application/pdf", $"invoice-{invoice.InvoiceNo}.pdf");
}).RequireAuthorization("MobileBearer");

// ---------- Financial periods ----------

endpoints.MapGet("/api/v1/mobile/financial-periods", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWalletReadService wallet,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !await access.HasFeatureAsync(user, "wallet", ct))
        return Results.Forbid();

    var months = await wallet.GetFinancialPeriodKeysAsync(buildingId, ct);
    var periods = new List<MobileFinancialPeriodDto>();
    foreach (var month in months)
    {
        var snapshot = await wallet.GetAdminSnapshotAsync(buildingId, month, ct);
        var totals = snapshot.Totals;
        periods.Add(new MobileFinancialPeriodDto(
            month, month, "open", DateTime.UtcNow, null,
            totals.TotalWallet, totals.Balance));
    }
    return Results.Ok(new MobileFinancialPeriodsPageResponse(periods.ToArray()));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/financial-periods/close", async (
    string periodId, string? month, string? reason, ClaimsPrincipal user,
    MobileRequestAuthorizer access, FinancialPeriodCloseService periodClose,
    TargetAccountIdentityResolver identityResolver, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId) || !Guid.TryParse(periodId, out var parsedPeriodId))
        return Results.BadRequest(new { error = "invalid_period_id" });

    var actorId = await identityResolver.ResolveAsync(user, ct);
    if (actorId is null) return Results.Forbid();

    try
    {
        await periodClose.CloseAsync(buildingId, parsedPeriodId, actorId.Value, reason, ct);
        return Results.Ok(new { success = true });
    }
    catch (ArgumentException ex) { return Results.ValidationProblem(new Dictionary<string, string[]> { ["period"] = [ex.Message] }); }
    catch (InvalidOperationException ex) { return Results.Conflict(new { error = ex.Message }); }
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

// ---------- Admin management (placeholders - backend services to be wired) ----------

endpoints.MapGet("/api/v1/mobile/admins", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "admin-management", ct))
        return Results.Forbid();

    var adminList = await admins.GetAdminsAsync();
    var result = adminList.Select(a => new MobileAdminDto(
        a.Uid, a.Name, a.Phone, a.BuildingIds, a.IsActive,
        a.Permissions.Count, a.Role, a.Email)).ToArray();
    return Results.Ok(new MobileAdminsPageResponse(result));
}).RequireAuthorization("MobileBearer");

endpoints.MapPatch("/api/v1/mobile/admins/{adminId}/status", async (
    string adminId, bool isActive, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "admin-management", ct))
        return Results.Forbid();

    if (!Guid.TryParse(adminId, out var parsedId)) return Results.BadRequest(new { error = "invalid_admin_id" });
    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    if (isActive) await admins.ActivateAsync(parsedId.ToString(), actorId);
    else await admins.DeactivateAsync(parsedId.ToString(), actorId);
    return Results.Ok(new { success = true, adminId, isActive });
}).RequireAuthorization("MobileBearer");

// ---------- Permissions (real binding) ----------

endpoints.MapGet("/api/v1/mobile/admins/{adminId}/permissions", async (
    string adminId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] AdminManagementService admins, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "admin-management", ct))
        return Results.Forbid();

    if (!Guid.TryParse(adminId, out var parsedId)) return Results.BadRequest(new { error = "invalid_admin_id" });
    var admin = await admins.GetAdminAsync(parsedId.ToString());
    if (admin is null) return Results.NotFound();

    var allPerms = AdminPermissions.All;
    var granted = new HashSet<string>(admin.Permissions, StringComparer.OrdinalIgnoreCase);
    var result = allPerms.Select(p => new MobilePermissionDto(
        p, granted.Contains(p))).ToArray();
    return Results.Ok(new MobilePermissionsPageResponse(adminId, admin.Name, result));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/admins/{adminId}/permissions/toggle", async (
    string adminId, string permission, bool enabled, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] AdminManagementService admins,
    CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "admin-management", ct))
        return Results.Forbid();

    if (!Guid.TryParse(adminId, out var parsedId)) return Results.BadRequest(new { error = "invalid_admin_id" });
    var admin = await admins.GetAdminAsync(parsedId.ToString());
    if (admin is null) return Results.NotFound();

    var perms = new HashSet<string>(admin.Permissions, StringComparer.OrdinalIgnoreCase);
    if (enabled) perms.Add(permission); else perms.Remove(permission);

    await admins.SyncPermissionsAsync(parsedId.ToString(), perms.ToList(),
        user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "");
    return Results.Ok(new { success = true, count = perms.Count });
}).RequireAuthorization("MobileBearer");

// ---------- Identity governance (real binding) ----------

endpoints.MapGet("/api/v1/mobile/identity", async (
    string? q, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();

    var page = await identity.GetPageAsync(q, ct);
    var people = page.Persons.Select(p => new MobileIdentityPersonDto(
        p.PersonId.ToString("D"), p.DisplayName, p.LegalName, p.Phone, p.Email, p.IsArchived)).ToArray();
    var accounts = page.Accounts.Select(x => new MobileIdentityAccountDto(
        x.AccountId.ToString("D"), x.PersonId.ToString("D"), x.PersonName, x.Status, x.MustChangePin,
        x.LastLoginAtUtc, x.ActiveCredentials, x.TwoFactorEnabled, x.UnusedRecoveryCodes, x.PreferenceCount)).ToArray();
    var occupancies = page.Occupancies.Select(x => new MobileIdentityOccupancyDto(
        x.OccupancyId.ToString("D"), x.PersonId.ToString("D"), x.PersonName, x.BuildingId, x.BuildingName,
        x.ApartmentId, x.ApartmentNumber, x.OccupancyType, x.IsPrimary, x.ValidFromUtc, x.ValidToUtc, x.IsCurrent)).ToArray();
    var roles = page.RoleAssignments.Select(x => new MobileIdentityRoleDto(
        x.AssignmentId.ToString("D"), x.AccountId.ToString("D"), x.PersonName, x.RoleKey, x.ScopeType,
        x.BuildingId, x.BuildingName, x.ApartmentId, x.ApartmentNumber, x.ValidFromUtc, x.ValidToUtc,
        x.RevokedAtUtc, x.GrantReason)).ToArray();
    var buildings = page.Buildings.Select(x => new MobileIdentityCatalogOptionDto(x.Key, $"{x.Detail} ({x.Title})", null)).ToArray();
    var apartments = page.Apartments.Select(x =>
    {
        var parts = x.Key.Split('|', 2);
        return new MobileIdentityCatalogOptionDto(parts.Length == 2 ? parts[1] : x.Key, x.Title,
            parts.Length == 2 ? parts[0] : x.Detail);
    }).ToArray();
    var roleOptions = page.RoleCatalog.Where(x => x.Status == "Active" && !string.Equals(x.Key, "superadmin", StringComparison.OrdinalIgnoreCase))
        .Select(x => new MobileIdentityCatalogOptionDto(x.Key, x.Title, x.Detail)).ToArray();
    return Results.Ok(new MobileIdentityPageResponse(people, accounts, occupancies, roles, buildings, apartments, roleOptions));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/person", async (
    MobileIdentityPersonMutationRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        return Results.Forbid();
    var result = await identity.CreatePersonAsync(request.DisplayName, request.LegalName,
        request.Phone, request.Email, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["person"] = [result.Message] });
}).RequireAuthorization("MobileBearer");

endpoints.MapPut("/api/v1/mobile/identity/person/{personId}", async (
    string personId, MobileIdentityPersonMutationRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
        !Guid.TryParse(personId, out var parsedId)) return Results.BadRequest(new { error = "invalid_identity_or_actor" });
    var result = await identity.UpdatePersonAsync(parsedId, request.DisplayName, request.LegalName,
        request.Phone, request.Email, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["person"] = [result.Message] });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/person/{personId}/archive", async (
    string personId, MobileIdentityArchiveRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
        !Guid.TryParse(personId, out var parsedId)) return Results.BadRequest(new { error = "invalid_identity_or_actor" });
    var result = await identity.SetPersonArchivedAsync(parsedId, request.Archived, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.Conflict(new { success = false, message = result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/person/{personId}/pending-account", async (
    string personId, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
        !Guid.TryParse(personId, out var parsedId)) return Results.BadRequest(new { error = "invalid_identity_or_actor" });
    var result = await identity.CreatePendingAccountAsync(parsedId, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.Conflict(new { success = false, message = result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/occupancy", async (
    MobileIdentityOccupancyMutationRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        return Results.Forbid();
    if (string.IsNullOrWhiteSpace(request.BuildingId) || string.IsNullOrWhiteSpace(request.ApartmentId))
        return Results.BadRequest(new { error = "building_and_apartment_required" });
    var result = await identity.CreateOccupancyAsync(request.PersonId, request.BuildingId, request.ApartmentId,
        request.OccupancyType, request.IsPrimary, request.ValidFromUtc, request.Notes, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["occupancy"] = [result.Message] });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/occupancy/{occupancyId}/end", async (
    string occupancyId, MobileIdentityEndOccupancyRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
        !Guid.TryParse(occupancyId, out var parsedId)) return Results.BadRequest(new { error = "invalid_occupancy_or_actor" });
    var result = await identity.EndOccupancyAsync(parsedId, request.ValidToUtc, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.Conflict(new { success = false, message = result.Message });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/role", async (
    MobileIdentityRoleMutationRequest request, ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId))
        return Results.Forbid();
    var result = await identity.GrantRoleAsync(request.AccountId, request.RoleKey, request.ScopeType,
        request.BuildingId, request.ApartmentId, request.ValidFromUtc, request.ValidToUtc, request.Reason, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.ValidationProblem(new Dictionary<string, string[]> { ["role"] = [result.Message] });
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/identity/role/{assignmentId}/revoke", async (
    string assignmentId, MobileIdentityRevokeRoleRequest request, ClaimsPrincipal user,
    MobileRequestAuthorizer access, [FromServices] IdentityGovernanceService identity, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase) ||
        user.HasClaim("impersonated", "true")) return Results.Forbid();
    if (!await access.IsCurrentContextValidAsync(user, ct) ||
        !await access.HasFeatureAsync(user, "identity-governance", ct)) return Results.Forbid();
    if (!Guid.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ||
        !Guid.TryParse(assignmentId, out var parsedId)) return Results.BadRequest(new { error = "invalid_assignment_or_actor" });
    var result = await identity.RevokeRoleAsync(parsedId, request.Reason, actorId, ct);
    return result.Success ? Results.Ok(new { success = true, message = result.Message })
        : Results.Conflict(new { success = false, message = result.Message });
}).RequireAuthorization("MobileBearer");

// ---------- Resident provisioning (real binding) ----------

endpoints.MapGet("/api/v1/mobile/provisioning/report", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentAccountProvisioningService provisioning, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "provisioning", ct))
        return Results.Forbid();

    var report = await provisioning.GetReportAsync(ct);
    return Results.Ok(new MobileProvisioningReportDto(
        report.Eligible, report.Provisionable, report.TotalPersons, report.TotalAccounts,
        report.ActiveAccounts, report.NonActiveAccounts, report.AccountsRequiringPinChange,
        "تقرير تفعيل الحسابات جاهز"));
}).RequireAuthorization("MobileBearer");

endpoints.MapPost("/api/v1/mobile/provisioning/batch", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access,
    [FromServices] ResidentAccountProvisioningService provisioning, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "provisioning", ct))
        return Results.Forbid();

    var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? "";
    var result = await provisioning.ProvisionBatchAsync(25, actorId, ct);
    return Results.Ok(new MobileProvisioningResultDto(
        result.Created > 0, result.Created, result.Skipped, result.RemainingProvisionable,
        "تمت معالجة الدفعة بنجاح"));
}).RequireAuthorization("MobileBearer");

// ---------- System health ----------

endpoints.MapGet("/api/v1/mobile/system/health", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, HealthCheckService healthChecks,
    TimeProvider timeProvider, CancellationToken ct) =>
{
    if (!await access.CanAccessSystemAsync(user, "system.health.view", ct))
        return Results.Forbid();

    var report = await healthChecks.CheckHealthAsync(cancellationToken: ct);
    using var process = System.Diagnostics.Process.GetCurrentProcess();
    var startedAtUtc = process.StartTime.ToUniversalTime();
    var uptime = (timeProvider.GetUtcNow().UtcDateTime - startedAtUtc).ToString("c", CultureInfo.InvariantCulture);
    var database = report.Entries.TryGetValue("Database", out var databaseCheck)
        ? databaseCheck.Status.ToString()
        : "غير محدد";
    var version = typeof(MobileApiRegistration).Assembly.GetName().Version?.ToString() ?? "غير محدد";
    var lastCheck = timeProvider.GetUtcNow().ToString("yyyy-MM-dd HH:mm:ss 'UTC'", CultureInfo.InvariantCulture);

    return Results.Ok(new MobileHealthPageResponse(new MobileHealthDto(
        report.Status.ToString(), version, uptime, database, lastCheck)));
}).RequireAuthorization("MobileBearer");

// ---------- Application logs (sanitized, paged) ----------

endpoints.MapGet("/api/v1/mobile/logs", async (
    int? page, int? pageSize, string? level, string? search, string? source, bool? hasException,
    ClaimsPrincipal user, MobileRequestAuthorizer access, ApplicationLogQueryService logs, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    if (!await access.HasFeatureAsync(user, "admin-management", ct))
        return Results.Forbid();

    var query = new ApplicationLogQuery
    {
        Page = Math.Clamp(page ?? 1, 1, 100),
        PageSize = Math.Clamp(pageSize ?? 50, 10, 100),
        Level = string.IsNullOrWhiteSpace(level) ? null : level.Trim(),
        Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
        Source = string.IsNullOrWhiteSpace(source) ? null : source.Trim(),
        HasException = hasException
    };
    var result = await logs.QueryPageAsync(query, ct);
    var entries = result.Items.Select((item, index) => new MobileLogEntryDto(
        string.IsNullOrWhiteSpace(item.CorrelationId)
            ? $"{item.Timestamp.UtcDateTime.Ticks}-{index}"
            : item.CorrelationId,
        item.Level, item.Message, item.SourceContext, item.Timestamp.UtcDateTime)).ToArray();
    return Results.Ok(new MobileLogsPageResponse(entries, result.TotalItems, result.CurrentPage, result.PageSize));
}).RequireAuthorization("MobileBearer");

// ---------- Presence (real) ----------

endpoints.MapGet("/api/v1/mobile/presence", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, PresenceService presence, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var byBuilding = await presence.GetByBuildingAsync(buildingId);
    var dtos = byBuilding.Select(kvp => new MobilePresenceDto(
        kvp.Key, kvp.Key, PresenceService.IsOnline(kvp.Value), kvp.Value.LastSeen
    )).ToList();
    return Results.Ok(new MobilePresencePageResponse(dtos));
}).RequireAuthorization("MobileBearer");

// ---------- DVR (real) ----------

endpoints.MapGet("/api/v1/mobile/dvrs", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, DvrService dvrs, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var devices = await dvrs.GetByBuildingAsync(buildingId);
    var dtos = devices.Select(d => new MobileDvrDto(
        d.Id, d.Name, d.IpAddress, d.IsActive ? "متصل" : "غير متصل", d.IsActive
    )).ToList();
    return Results.Ok(new MobileDvrsPageResponse(dtos));
}).RequireAuthorization("MobileBearer");

// ---------- Help (static catalog) ----------

endpoints.MapGet("/api/v1/mobile/help/topics", async () =>
{
    var topics = new[]
    {
        new MobileHelpTopicDto("help-1", "كيفية دفع الإيجار", "المالية",
            "يمكنك دفع الإيجار عبر صفحة المحفظة في التطبيق.", null),
        new MobileHelpTopicDto("help-2", "كيفية تحديث رقم الهاتف", "الحساب",
            "راسل إدارة المبنى لتحديث رقم هاتفك المسجل.", null),
        new MobileHelpTopicDto("help-3", "كيفية الدخول عبر رمز QR", "الأمن",
            "امسح رمز QR الموجود على باب الشقة للدخول السريع.", null),
    };
    return Results.Ok(new MobileHelpPageResponse(topics));
}).RequireAuthorization("MobileBearer");

// ---------- WhatsApp (real) ----------

endpoints.MapGet("/api/v1/mobile/whatsapp/templates", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, TargetWhatsAppService whatsApp, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    var index = await whatsApp.GetIndexAsync(buildingId, ct);
    if (index is null) return Results.NotFound();
    var dtos = index.SavedTemplates.Select(t => new MobileWhatsAppTemplateDto(
        t.Id.ToString("N"), t.Name, t.Message, true
    )).ToList();
    return Results.Ok(new MobileWhatsAppPageResponse(dtos));
}).RequireAuthorization("MobileBearer");

// ---------- QR Access links (real) ----------

endpoints.MapGet("/api/v1/mobile/qr/access-links", async (
    ClaimsPrincipal user, MobileRequestAuthorizer access, CancellationToken ct) =>
{
    if (!string.Equals(user.FindFirstValue(ClaimTypes.Role), "admin", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(user.FindFirstValue(ClaimTypes.Role), "superadmin", StringComparison.OrdinalIgnoreCase))
        return Results.Forbid();
    var buildingId = user.FindFirstValue("building_id");
    if (string.IsNullOrWhiteSpace(buildingId)) return Results.Forbid();
    // QrTokenStoreService لا exposes قائمة بالروابط النشطة per building،
    // تُنشأ الروابط عبر endpoint /api/v1/mobile/qr/access-link وتُعرض في صفحة QR.
    return Results.Ok(new MobileQrAccessPageResponse(Array.Empty<MobileQrAccessDto>()));
}).RequireAuthorization("MobileBearer");
    }
}
