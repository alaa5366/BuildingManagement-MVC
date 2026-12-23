using System.Security.Claims;
using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.EntityFrameworkCore;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the public home pages, the access-denied explanation page, the
/// generic status-code page and the error page of <see cref="HomeController"/>.
/// </summary>
public sealed class HomeControllerTests
{
    private static HomeController CreateController(DefaultHttpContext? httpContext = null)
    {
        httpContext ??= new DefaultHttpContext();
        var controller = new HomeController
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    private static DefaultHttpContext CreateHttpContext(bool authenticated)
    {
        var httpContext = new DefaultHttpContext();
        if (authenticated)
        {
            httpContext.User = new ClaimsPrincipal(
                new ClaimsIdentity(new[] { new Claim(ClaimTypes.Name, "tester") }, "TestAuth"));
        }

        return httpContext;
    }

    [Fact]
    public void Index_ReturnsTheLandingView()
    {
        var result = CreateController().Index();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewName);
    }

    [Fact]
    public void Privacy_ReturnsThePrivacyView()
    {
        var result = CreateController().Privacy();

        var view = Assert.IsType<ViewResult>(result);
        Assert.Null(view.ViewName);
    }

    [Theory]
    [InlineData(false, "TenantContextMismatch", "العمارة المحددة لا تتطابق مع مساحة العمل المرتبطة بهذا الحساب. اختر مساحة العمل الصحيحة.")]
    [InlineData(true, null, "لا يملك حسابك الصلاحية اللازمة لتنفيذ هذا الإجراء أو عرض هذه الصفحة.")]
    public void AccessDenied_SetsForbiddenStatusAndExplainsTheReason(bool authenticated, string? reason, string expectedMessage)
    {
        var httpContext = CreateHttpContext(authenticated);
        var controller = CreateController(httpContext);

        var result = controller.AccessDenied(reason);

        Assert.IsType<ViewResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, httpContext.Response.StatusCode);
        Assert.Equal("غير مسموح بالوصول", Assert.IsType<string>(controller.ViewData["Title"]));
        Assert.Equal(expectedMessage, Assert.IsType<string>(controller.ViewData["ErrorMessage"]));
        Assert.Equal(!authenticated, Assert.IsType<bool>(controller.ViewData["ShowLogin"]));
    }

    [Theory]
    [InlineData(StatusCodes.Status404NotFound, "الصفحة غير موجودة")]
    [InlineData(StatusCodes.Status423Locked, "الاشتراك مقيّد")]
    public void HttpStatusCodePage_ForSupportedCode_EchoesStatusAndTitle(int code, string expectedTitle)
    {
        var controller = CreateController();

        var result = controller.HttpStatusCodePage(code);

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("StatusCode", view.ViewName);
        Assert.Equal(code, controller.Response.StatusCode);
        Assert.Equal(expectedTitle, Assert.IsType<string>(controller.ViewData["Title"]));
        Assert.Equal(code, Assert.IsType<int>(controller.ViewData["StatusCode"]));
        Assert.Equal(controller.HttpContext.TraceIdentifier, Assert.IsType<string>(controller.ViewData["TraceId"]));
    }

    [Fact]
    public void HttpStatusCodePage_ForUnsupportedCode_FallsBackToServerError()
    {
        var controller = CreateController();

        controller.HttpStatusCodePage(418);

        Assert.Equal(StatusCodes.Status500InternalServerError, controller.Response.StatusCode);
        Assert.Equal(StatusCodes.Status500InternalServerError, Assert.IsType<int>(controller.ViewData["StatusCode"]));
        Assert.Equal("حدث خطأ", Assert.IsType<string>(controller.ViewData["Title"]));
    }

    [Fact]
    public void HttpStatusCodePage_For403_UsesTheTenantAccessReason()
    {
        var controller = CreateController();
        controller.HttpContext.Items["TenantAccessReason"] = "BuildingNotAssignedToTenant";

        controller.HttpStatusCodePage(StatusCodes.Status403Forbidden);

        Assert.Equal(StatusCodes.Status403Forbidden, controller.Response.StatusCode);
        Assert.Equal(
            "هذه العمارة غير مخصصة لاشتراك نشط لهذا الحساب. يرجى التواصل مع مسؤول المنصة.",
            Assert.IsType<string>(controller.ViewData["ErrorMessage"]));
    }

    [Fact]
    public void Error_Returns500ByDefault_And409ForConcurrencyConflicts()
    {
        var plain = CreateController();

        Assert.IsType<ViewResult>(plain.Error());
        Assert.Equal(StatusCodes.Status500InternalServerError, plain.Response.StatusCode);
        Assert.Equal(plain.HttpContext.TraceIdentifier, Assert.IsType<string>(plain.ViewData["TraceId"]));

        var httpContext = new DefaultHttpContext();
        var feature = new Mock<IExceptionHandlerPathFeature>();
        feature.SetupGet(f => f.Error).Returns(new DbUpdateConcurrencyException());
        httpContext.Features.Set<IExceptionHandlerPathFeature>(feature.Object);
        var conflict = CreateController(httpContext);

        Assert.IsType<ViewResult>(conflict.Error());
        Assert.Equal(StatusCodes.Status409Conflict, conflict.Response.StatusCode);
        Assert.NotNull(conflict.ViewData["ErrorMessage"]);
    }
}
