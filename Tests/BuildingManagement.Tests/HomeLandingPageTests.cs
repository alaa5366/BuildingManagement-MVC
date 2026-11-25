using System.Reflection;
using BuildingManagementMvc.Controllers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class HomeLandingPageTests
{
    [Fact]
    public void Index_renders_the_public_landing_page()
    {
        var controller = new HomeController();

        var result = controller.Index();

        Assert.IsType<ViewResult>(result);
        Assert.Null(Assert.IsType<ViewResult>(result).ViewName);
    }

    [Fact]
    public void Index_allows_anonymous_visitors()
    {
        var attribute = typeof(HomeController)
            .GetMethod(nameof(HomeController.Index))!
            .GetCustomAttribute<AllowAnonymousAttribute>();

        Assert.NotNull(attribute);
    }
}
