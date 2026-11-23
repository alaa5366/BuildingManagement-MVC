using System.Security.Claims;

namespace BuildingManagementMvc.Services;

/// <summary>
/// Enforces read-only mode for tenants whose trial/subscription entitlement has ended.
/// Billing and account-recovery actions remain available; tenant data is never deleted.
/// </summary>
public sealed class TenantSubscriptionReadOnlyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantSubscriptionReadOnlyMiddleware> _logger;

    /// <summary>Initializes the tenant subscription enforcement middleware.</summary>
    public TenantSubscriptionReadOnlyMiddleware(
        RequestDelegate next,
        ILogger<TenantSubscriptionReadOnlyMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    /// <summary>Evaluates the current tenant and blocks non-billing writes when it is read-only.</summary>
    public async Task InvokeAsync(HttpContext context, TenantSubscriptionAccessService accessService)
    {
        if (context.User.Identity?.IsAuthenticated != true ||
            !Guid.TryParse(context.User.FindFirst("tenant_id")?.Value, out var tenantId))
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

    private static bool IsWriteMethod(string method) =>
        HttpMethods.IsPost(method) || HttpMethods.IsPut(method) ||
        HttpMethods.IsPatch(method) || HttpMethods.IsDelete(method);

    private static bool IsAllowedReadOnlyWrite(PathString path) =>
        path.StartsWithSegments("/Account", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWithSegments("/TenantBilling/SubmitPayment", StringComparison.OrdinalIgnoreCase);
}
