using System.Reflection;
using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the anonymous help screen. <see cref="HelpController"/> exposes a single
/// unguarded action, so there are no guard or not-found branches to exercise.
/// </summary>
public sealed class HelpControllerTests
{
    private static HelpController CreateController()
    {
        var httpContext = new DefaultHttpContext();
        var controller = new HelpController
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext }
        };
        controller.TempData = new TempDataDictionary(httpContext, new Mock<ITempDataProvider>().Object);
        return controller;
    }

    [Fact]
    public void Index_ReturnsAViewResult()
    {
        var result = CreateController().Index();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public void Index_RendersTheDefaultHelpView()
    {
        var view = Assert.IsType<ViewResult>(CreateController().Index());

        Assert.Null(view.ViewName);
    }

    [Fact]
    public void Index_ReturnsNoModel()
    {
        var view = Assert.IsType<ViewResult>(CreateController().Index());

        Assert.Null(view.ViewData.Model);
    }

    [Fact]
    public void Index_IsReachableWithoutAnAuthenticatedUser()
    {
        var controller = CreateController();
        Assert.False(controller.HttpContext.User.Identity?.IsAuthenticated ?? false);

        var result = controller.Index();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public void HelpController_AllowsAnonymousAccess()
    {
        var attribute = typeof(HelpController).GetCustomAttribute<AllowAnonymousAttribute>();

        Assert.NotNull(attribute);
    }

    [Fact]
    public void HelpController_HasNoAuthorizeGuard()
    {
        var index = typeof(HelpController).GetMethod(nameof(HelpController.Index));

        Assert.NotNull(index);
        Assert.Empty(typeof(HelpController).GetCustomAttributes<AuthorizeAttribute>(inherit: true));
        Assert.Empty(index!.GetCustomAttributes<AuthorizeAttribute>(inherit: true));
    }
}
