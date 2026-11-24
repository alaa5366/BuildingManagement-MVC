using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class SharedErrorPageTests
{
    private static HomeController CreateController()
    {
        var controller = new HomeController();
        controller.ControllerContext = new ControllerContext
        {
            HttpContext = new DefaultHttpContext()
        };
        return controller;
    }

    [Theory]
    [InlineData(400)]
    [InlineData(401)]
    [InlineData(403)]
    [InlineData(404)]
    [InlineData(405)]
    [InlineData(409)]
    [InlineData(410)]
    [InlineData(422)]
    [InlineData(423)]
    [InlineData(429)]
    [InlineData(500)]
    [InlineData(502)]
    [InlineData(503)]
    public void StatusCode_returns_shared_view_and_preserves_http_status(int statusCode)
    {
        var controller = CreateController();

        var result = controller.HttpStatusCodePage(statusCode);

        Assert.IsType<ViewResult>(result);
        Assert.Equal("StatusCode", Assert.IsType<ViewResult>(result).ViewName);
        Assert.Equal(statusCode, controller.Response.StatusCode);
    }

    [Fact]
    public void Unsupported_status_code_is_safely_mapped_to_internal_server_error()
    {
        var controller = CreateController();

        controller.HttpStatusCodePage(302);

        Assert.Equal(StatusCodes.Status500InternalServerError, controller.Response.StatusCode);
    }

    [Theory]
    [InlineData("BuildingNotAssignedToTenant", "هذه العمارة غير مخصصة حاليًا لاشتراك العميل. يرجى التواصل مع مسؤول المنصة.")]
    [InlineData("FeatureNotIncluded", "هذه الخاصية غير متاحة ضمن الباقة الحالية أو لم يتم تفعيلها لهذا الاشتراك.")]
    [InlineData("SubscriptionUnavailable", "لا يوجد اشتراك نشط يسمح باستخدام هذه الخاصية حاليًا. راجع حالة الاشتراك والفوترة.")]
    [InlineData("ApartmentUnavailable", "لا يمكن عرض التصويتات أو المشاركة فيها لأن الشقة مغلقة أو غير مفعّلة حاليًا. يُرجى مراجعة إدارة العمارة.")]
    public void AccessDenied_explains_the_specific_access_reason(string reason, string expectedMessage)
    {
        var controller = CreateController();

        var result = controller.AccessDenied(reason);

        Assert.IsType<ViewResult>(result);
        Assert.Equal(StatusCodes.Status403Forbidden, controller.Response.StatusCode);
        Assert.Equal(expectedMessage, controller.ViewBag.ErrorMessage);
    }
}
