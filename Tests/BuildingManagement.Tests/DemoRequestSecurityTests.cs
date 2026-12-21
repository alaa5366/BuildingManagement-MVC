using System.Reflection;
using System.ComponentModel.DataAnnotations;
using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace BuildingManagement.Tests;

public sealed class DemoRequestSecurityTests
{
    [Fact]
    public void Public_demo_request_controller_allows_anonymous_visitors()
    {
        Assert.NotNull(typeof(DemoRequestController).GetCustomAttribute<AllowAnonymousAttribute>());
    }

    [Fact]
    public void Demo_request_post_is_rate_limited()
    {
        var method = typeof(DemoRequestController).GetMethod(nameof(DemoRequestController.Index),
            new[] { typeof(DemoRequestCreateVm), typeof(CancellationToken) });

        Assert.NotNull(method);
        Assert.Equal("demo-request", method!.GetCustomAttribute<EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task Honeypot_submission_is_discarded_without_database_access()
    {
        var controller = new DemoRequestController(new DemoRequestService(null!, NullLogger<DemoRequestService>.Instance));

        var result = await controller.Index(
            new DemoRequestCreateVm { Website = "bot-filled-this" }, CancellationToken.None);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(DemoRequestController.Thanks), redirect.ActionName);
    }

    [Fact]
    public async Task Unknown_building_count_range_is_rejected_before_database_access()
    {
        var controller = new DemoRequestController(new DemoRequestService(null!, NullLogger<DemoRequestService>.Instance));
        var model = new DemoRequestCreateVm
        {
            Name = "Test User",
            Organization = "Example Organization",
            Email = "person@example.com",
            BuildingCountRange = "999",
            PrivacyConsent = true
        };

        var result = await controller.Index(model, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.False(controller.ModelState.IsValid);
        Assert.Contains(nameof(model.BuildingCountRange), controller.ModelState.Keys);
    }

    [Fact]
    public void Demo_request_captures_only_safe_campaign_tags_from_the_landing_url()
    {
        var controller = new DemoRequestController(new DemoRequestService(null!, NullLogger<DemoRequestService>.Instance));

        var result = Assert.IsType<ViewResult>(
            controller.Index("trial", "Facebook", "social", "november-launch"));

        var model = Assert.IsType<DemoRequestCreateVm>(result.Model);
        Assert.Equal("facebook", model.UtmSource);
        Assert.Equal("social", model.UtmMedium);
        Assert.Equal("november-launch", model.UtmCampaign);
        Assert.Contains("Free trial activation request.", model.Message);
    }

    [Fact]
    public void Demo_request_ignores_unsafe_campaign_tags()
    {
        var controller = new DemoRequestController(new DemoRequestService(null!, NullLogger<DemoRequestService>.Instance));

        var result = Assert.IsType<ViewResult>(
            controller.Index(null, "<script>alert(1)</script>", "social media", "launch"));

        var model = Assert.IsType<DemoRequestCreateVm>(result.Model);
        Assert.Null(model.UtmSource);
        Assert.Null(model.UtmMedium);
        Assert.Equal("launch", model.UtmCampaign);
    }

    [Fact]
    public async Task Demo_request_submission_keeps_campaign_source_with_customer_message()
    {
        var controller = new DemoRequestController(new DemoRequestService(null!, NullLogger<DemoRequestService>.Instance));
        var model = new DemoRequestCreateVm
        {
            Name = "Test User",
            Organization = "Example Building",
            Email = "person@example.com",
            Message = "Please contact me.",
            UtmSource = "facebook",
            UtmMedium = "social",
            UtmCampaign = "november_2026_launch",
            PrivacyConsent = false
        };

        var result = await controller.Index(model, CancellationToken.None);

        Assert.IsType<ViewResult>(result);
        Assert.Contains("Please contact me.", model.Message);
        Assert.Contains("Campaign attribution: source=facebook | medium=social | campaign=november_2026_launch", model.Message);
    }

    [Fact]
    public void Organization_is_optional_for_individual_demo_requesters()
    {
        var property = typeof(DemoRequestCreateVm).GetProperty(nameof(DemoRequestCreateVm.Organization));

        Assert.NotNull(property);
        Assert.Null(Attribute.GetCustomAttribute(property!, typeof(RequiredAttribute)));
        Assert.NotNull(Attribute.GetCustomAttribute(property!, typeof(StringLengthAttribute)));
    }

    [Fact]
    public void Demo_request_status_values_are_stable_and_bounded()
    {
        Assert.Equal((byte)0, (byte)DemoRequestStatus.New);
        Assert.Equal((byte)4, (byte)DemoRequestStatus.Spam);
        Assert.All(Enum.GetValues<DemoRequestStatus>(), status => Assert.InRange((byte)status, (byte)0, (byte)4));
    }

    [Fact]
    public void Demo_request_administration_is_restricted_to_platform_superadmins()
    {
        var authorization = typeof(SaasPlatformController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(authorization);
        Assert.Equal("superadmin", authorization!.Roles);
    }

    [Fact]
    public void Demo_request_status_updates_require_post_and_antiforgery_validation()
    {
        var method = typeof(SaasPlatformController).GetMethod(nameof(SaasPlatformController.UpdateDemoRequestStatus));

        Assert.NotNull(method);
        Assert.NotNull(method!.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }
}
