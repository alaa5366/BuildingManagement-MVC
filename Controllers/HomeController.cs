using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagementMvc.Controllers;
// ============================================================
//  HomeController	الصفحة الرئيسية (Redirect → LoginChoice)
// ============================================================
/// <summary>
/// Public landing endpoints: home redirect, privacy page and the error page.
/// </summary>
public class HomeController : Controller
{
    /// <summary>
    /// Shows the main page of the home screen.
    /// </summary>
    public IActionResult Index()
    {
        return RedirectToAction("LoginChoice", "Account");
    }

    /// <summary>
    /// Shows the privacy page.
    /// </summary>
    public IActionResult Privacy()
    {
        return View();
    }

    /// <summary>Displays a clear explanation when an authenticated user is denied access.</summary>
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult AccessDenied(string? reason = null)
    {
        Response.StatusCode = StatusCodes.Status403Forbidden;
        ViewData["Title"] = "غير مسموح بالوصول";
        ViewBag.ErrorTitle = "غير مسموح بالوصول";
        ViewBag.ErrorMessage = reason switch
        {
            "BuildingNotAssignedToTenant" => "هذه العمارة غير مخصصة حاليًا لاشتراك العميل. يرجى التواصل مع مسؤول المنصة.",
            "TenantContextMismatch" => "العمارة المحددة لا تتطابق مع مساحة العمل المرتبطة بهذا الحساب. اختر مساحة العمل الصحيحة.",
            "BuildingNotFound" => "العمارة المطلوبة غير موجودة أو لم تعد متاحة.",
            "FeatureNotIncluded" => "هذه الخاصية غير متاحة ضمن الباقة الحالية أو لم يتم تفعيلها لهذا الاشتراك.",
            "SubscriptionUnavailable" => "لا يوجد اشتراك نشط يسمح باستخدام هذه الخاصية حاليًا. راجع حالة الاشتراك والفوترة.",
            "TenantUnavailable" => "حساب العميل غير نشط حاليًا. يرجى التواصل مع مسؤول المنصة.",
            "SubscriptionReadOnly" => "الاشتراك في وضع القراءة فقط. يمكنك مراجعة صفحة الفوترة لتجديد الاشتراك أو معالجة حالة الدفع.",
            "StepUpRequired" => "هذه العملية تتطلب إكمال خطوة تحقق إضافية قبل المتابعة.",
            _ => "لا يملك حسابك الصلاحية اللازمة لتنفيذ هذا الإجراء أو عرض هذه الصفحة."
        };
        ViewBag.ShowLogin = User.Identity?.IsAuthenticated != true;
        return View();
    }

    /// <summary>Renders a friendly page for otherwise-empty browser HTTP error responses.</summary>
    [Microsoft.AspNetCore.Authorization.AllowAnonymous]
    [IgnoreAntiforgeryToken]
    [Route("/Home/StatusCode/{code:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult StatusCode(int code)
    {
        var supported = new[]
        {
            StatusCodes.Status400BadRequest, StatusCodes.Status403Forbidden,
            StatusCodes.Status404NotFound, StatusCodes.Status408RequestTimeout,
            StatusCodes.Status409Conflict, StatusCodes.Status423Locked,
            StatusCodes.Status429TooManyRequests, StatusCodes.Status500InternalServerError,
            StatusCodes.Status503ServiceUnavailable
        };
        if (!supported.Contains(code))
            code = StatusCodes.Status500InternalServerError;

        Response.StatusCode = code;
        ViewData["Title"] = code switch
        {
            404 => "الصفحة غير موجودة",
            423 => "الاشتراك مقيّد",
            429 => "طلبات كثيرة",
            500 or 503 => "حدث خطأ",
            _ => "تعذر إكمال الطلب"
        };
        ViewBag.StatusCode = code;
        ViewBag.ErrorMessage = code switch
        {
            400 => "تعذر فهم الطلب. راجع البيانات وحاول مرة أخرى.",
            403 => HttpContext.Items["TenantAccessReason"]?.ToString() switch
            {
                "BuildingNotAssignedToTenant" => "هذه العمارة غير مخصصة لاشتراك نشط لهذا الحساب. يرجى التواصل مع مسؤول المنصة.",
                "TenantContextMismatch" => "مساحة العمل الحالية لا تسمح بفتح هذه العمارة.",
                "BuildingNotFound" => "العمارة المطلوبة غير موجودة أو لم تعد متاحة.",
                _ => "ليست لديك صلاحية الوصول إلى هذا المحتوى."
            },
            404 => "الصفحة أو السجل المطلوب غير موجود، أو لم يعد متاحًا.",
            408 => "استغرق الطلب وقتًا أطول من المسموح. حاول مرة أخرى.",
            409 => "حدث تعارض مع تحديث آخر للبيانات. أعد تحميل الصفحة ثم حاول مرة أخرى.",
            423 => "الاشتراك في وضع القراءة فقط؛ لذلك تم إيقاف عمليات الإضافة والتعديل والحذف مؤقتًا. البيانات محفوظة ويمكن مراجعة الفوترة لاستعادة الكتابة.",
            429 => "تم إرسال عدد كبير من الطلبات خلال وقت قصير. انتظر قليلًا ثم حاول مرة أخرى.",
            503 => "الخدمة غير متاحة مؤقتًا. حاول مرة أخرى بعد قليل.",
            _ => "حدث خطأ غير متوقع. لم نتمكن من إكمال طلبك. إذا تكرر الخطأ، أرسل رقم التتبع إلى الدعم."
        };
        ViewBag.TraceId = HttpContext.TraceIdentifier;
        return View("StatusCode");
    }

    /// <summary>
    /// Shows the error page.
    /// </summary>
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        ViewBag.TraceId = HttpContext.TraceIdentifier;
        var exception = HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>()?.Error;
        if (exception is Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
        {
            Response.StatusCode = StatusCodes.Status409Conflict;
            ViewBag.ErrorMessage = "تم تعديل بيانات العمارة بواسطة مستخدم آخر. أعد تحميل الصفحة ثم حاول مرة أخرى.";
        }
        return View();
    }
}
