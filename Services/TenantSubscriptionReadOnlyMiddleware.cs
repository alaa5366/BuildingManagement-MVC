using BuildingManagementMvc.Data;
using Microsoft.EntityFrameworkCore;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Enforces tenant assignment and read-only mode for tenant-owned building workspaces.
/// Legacy unassigned buildings remain available only until the first SaaS tenant is provisioned.
/// Billing and account-recovery actions remain available; customer data is never deleted.
/// </summary>
public sealed class TenantSubscriptionReadOnlyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantSubscriptionReadOnlyMiddleware> _logger;
    private readonly IDbContextFactory<AppDbContext> _dbFactory;
    private readonly bool _allowLegacyUnassignedBuildings;

    /// <summary>Initializes the tenant subscription enforcement middleware.</summary>
    public TenantSubscriptionReadOnlyMiddleware(
        RequestDelegate next,
        ILogger<TenantSubscriptionReadOnlyMiddleware> logger,
        IDbContextFactory<AppDbContext> dbFactory,
        IConfiguration configuration)
    {
        _next = next;
        _logger = logger;
        _dbFactory = dbFactory;
        _allowLegacyUnassignedBuildings = configuration.GetValue("Saas:AllowLegacyUnassignedBuildings", false);
    }

    /// <summary>Validates the selected building's tenant boundary and subscription write mode.</summary>
    public async Task InvokeAsync(HttpContext context, TenantSubscriptionAccessService accessService)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            context.Request.Path.StartsWithSegments("/Account", StringComparison.OrdinalIgnoreCase))
        {
            await _next(context);
            return;
        }

        var tenantClaim = context.User.FindFirst("tenant_id")?.Value;

        // Platform SuperAdmins remain platform-scoped unless they deliberately enter a tenant context.
        if (context.User.IsInRole("superadmin") && string.IsNullOrWhiteSpace(tenantClaim))
        {
            await _next(context);
            return;
        }

        var buildingId = context.User.FindFirst("buildingId")?.Value;
        if (!string.IsNullOrWhiteSpace(buildingId))
        {
            await using var db = await _dbFactory.CreateDbContextAsync(context.RequestAborted);
            var assignedTenantId = await db.Buildings.AsNoTracking()
                .Where(item => item.Id == buildingId)
                .Select(item => item.TenantId)
                .SingleOrDefaultAsync(context.RequestAborted);

            var buildingExists = await db.Buildings.AsNoTracking()
                .AnyAsync(item => item.Id == buildingId, context.RequestAborted);
            if (!buildingExists)
            {
                await ForbidBuildingAccessAsync(context, "BuildingNotFound");
                return;
            }

            if (!assignedTenantId.HasValue)
            {
                // SaaS cutover: once a tenant has been provisioned, an unassigned building
                // must not inherit unrestricted legacy access from another tenant's subscription.
                // Set Saas:AllowLegacyUnassignedBuildings=true only for an explicitly approved
                // hybrid migration period.
                var hasProvisionedTenant = await db.Tenants.AsNoTracking().AnyAsync(context.RequestAborted);
                if (!string.IsNullOrWhiteSpace(tenantClaim) ||
                    (hasProvisionedTenant && !_allowLegacyUnassignedBuildings))
                {
                    await ForbidBuildingAccessAsync(context, "BuildingNotAssignedToTenant");
                    return;
                }

                await _next(context);
                return;
            }

            if (!Guid.TryParse(tenantClaim, out var claimedTenantId) ||
                claimedTenantId != assignedTenantId.Value)
            {
                await ForbidBuildingAccessAsync(context, "TenantContextMismatch");
                return;
            }
        }

        if (!Guid.TryParse(tenantClaim, out var tenantId))
        {
            await _next(context);
            return;
        }

        var decision = await accessService.EvaluateAsync(tenantId, context.RequestAborted);
        context.Items["TenantAccessMode"] = decision.ReadOnly ? "ReadOnly" : "Full";
        context.Items["TenantAccessReason"] = decision.Reason;
        context.Response.Headers["X-Tenant-Access-Mode"] = decision.ReadOnly ? "ReadOnly" : "Full";

        if (decision.ReadOnly && IsWriteMethod(context.Request.Method) && !IsAllowedReadOnlyWrite(context.Request.Path))
        {
            _logger.LogInformation(
                "Blocked tenant write for tenant {TenantId}; access mode {Reason}; path {Path}",
                tenantId, decision.Reason, context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status423Locked;
            context.Response.ContentType = "text/plain; charset=utf-8";
            await context.Response.WriteAsync(
                "حساب العميل في وضع القراءة فقط بسبب انتهاء التجربة أو الاشتراك. يمكن لمالك العميل أو مدير الفوترة إرسال إثبات الدفع من صفحة الفوترة.",
                context.RequestAborted);
            return;
        }

        await _next(context);
    }

    private async Task ForbidBuildingAccessAsync(HttpContext context, string reason)
    {
        _logger.LogWarning(
            "Blocked building workspace outside its SaaS tenant boundary; reason {Reason}; account {AccountId}; path {Path}",
            reason,
            context.User.FindFirst("accountId")?.Value ?? context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value ?? "unknown",
            context.Request.Path);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        context.Response.ContentType = "text/plain; charset=utf-8";
        await context.Response.WriteAsync(
            "هذا المبنى غير مرتبط باشتراك SaaS صالح لهذا الحساب. يرجى التواصل مع مسؤول المنصة لتفعيل اشتراك مستقل.",
            context.RequestAborted);
    }

    private static bool IsWriteMethod(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);

    private static bool IsAllowedReadOnlyWrite(PathString path) =>
        path.StartsWithSegments("/Account", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/TenantBilling/SubmitPayment", StringComparison.OrdinalIgnoreCase);
}
