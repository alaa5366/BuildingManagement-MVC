using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// Covers the set-PIN link flow of Controllers/AccountController.Pin.cs:
/// token resolution (missing, tampered, wrong purpose, unknown apartment),
/// PIN format and confirmation guards, and single-use token consumption.
/// </summary>
public sealed class AccountSetPinCoverageS19Tests
{
    private readonly AccountControllerFixtureCoverageS19 _fixture = new();

    private string TokenFor(
        string buildingId, string apartmentId, string purpose = "setpin", TimeSpan? validity = null) =>
        _fixture.CreateQrSecurity().GenerateQuickToken(new QuickQrOptions
        {
            BuildingId = buildingId,
            AptId = apartmentId,
            Purpose = purpose,
            Validity = validity ?? TimeSpan.FromMinutes(5),
            OneTime = true
        });

    [Fact]
    public async Task SetPin_Get_WithAnEmptyToken_ShowsTheInvalidTokenError()
    {
        var result = await _fixture.CreateController().SetPin("", _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(view.ViewData["Error"]);
    }

    [Fact]
    public async Task SetPin_Get_WithATamperedToken_ShowsTheError()
    {
        var result = await _fixture.CreateController().SetPin("v2.garbage", _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(view.ViewData["Error"]);
    }

    [Fact]
    public async Task SetPin_Get_WithALoginPurposeToken_ShowsTheInvalidTokenError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var token = TokenFor(seeded.BuildingId, seeded.ApartmentId, purpose: "login");

        var result = await _fixture.CreateController().SetPin(token, _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
    }

    [Fact]
    public async Task SetPin_Get_WhenTheApartmentDoesNotExist_ShowsTheError()
    {
        await _fixture.SeedBuildingAsync();
        var token = TokenFor("building-1", "missing-apartment");

        var result = await _fixture.CreateController().SetPin(token, _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.NotNull(view.ViewData["Error"]);
    }

    [Fact]
    public async Task SetPin_Get_WithAValidToken_RendersTheForm()
    {
        var seeded = await _fixture.SeedBuildingAsync();

        var result = await _fixture.CreateController().SetPin(
            TokenFor(seeded.BuildingId, seeded.ApartmentId), _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("SetPin", view.ViewName);
        Assert.Equal(101, (int)view.ViewData["AptNumber"]!);
        Assert.Equal("Tower building-1", (string)view.ViewData["BuildingName"]!);
    }

    [Fact]
    public async Task SetPin_Post_WithAnInvalidPin_ShowsTheFormatError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var controller = _fixture.CreateController();

        var result = await controller.SetPin(
            TokenFor(seeded.BuildingId, seeded.ApartmentId), "123", "123", _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("SetPin", view.ViewName);
        Assert.NotNull(view.ViewData["FormError"]);
    }

    [Fact]
    public async Task SetPin_Post_WithAMismatchedConfirmation_ShowsTheConfirmationError()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var controller = _fixture.CreateController();

        var result = await controller.SetPin(
            TokenFor(seeded.BuildingId, seeded.ApartmentId), "123456", "654321",
            _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("SetPin", view.ViewName);
        Assert.NotNull(view.ViewData["FormError"]);
    }

    [Fact]
    public async Task SetPin_Post_WithAValidPin_ReportsThatTheApartmentLinkCannotChangePersonalPins()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var controller = _fixture.CreateController();

        var result = await controller.SetPin(
            TokenFor(seeded.BuildingId, seeded.ApartmentId), "123456", "123456",
            _fixture.CreateQrSecurity());

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("QuickLoginError", view.ViewName);
        Assert.Contains("رابط الشقة", (string)view.ViewData["Error"]!);
    }

    [Fact]
    public async Task SetPin_Post_WithAConsumedToken_ReportsTheTokenWasAlreadyUsed()
    {
        var seeded = await _fixture.SeedBuildingAsync();
        var token = TokenFor(seeded.BuildingId, seeded.ApartmentId);
        var controller = _fixture.CreateController();
        var first = await controller.SetPin(
            token, "123456", "123456", _fixture.CreateQrSecurity());
        var firstError = Assert.IsType<ViewResult>(first).ViewData["Error"];

        var second = await controller.SetPin(
            token, "123456", "123456", _fixture.CreateQrSecurity());

        var secondView = Assert.IsType<ViewResult>(second);
        Assert.Equal("QuickLoginError", secondView.ViewName);
        Assert.NotNull(secondView.ViewData["Error"]);
        Assert.NotEqual(firstError, secondView.ViewData["Error"]);
    }
}
