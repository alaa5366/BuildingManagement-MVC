using BuildingManagementMvc.Controllers;
using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Moq;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// Raises coverage of the unified phone/PIN sign-in of AccountController: a resident
/// with a valid credential is resolved to its apartment scope, cloned into a role
/// context, signed in and redirected to the resident home.
/// </summary>
public sealed class AccountResidentLoginCoverageS20Tests
{
    [Fact]
    public async Task UnifiedLogin_WithValidResidentCredentials_SignsInAndRedirectsHome()
    {
        var harness = new AccountControllerHarnessCoverageS20();
        var tenantId = await harness.SeedTenantAsync();
        await harness.SeedBuildingAsync(tenantId);
        var resident = await harness.SeedAccountAsync(
            "resident", AccountControllerHarnessCoverageS20.BuildingId,
            AccountControllerHarnessCoverageS20.ApartmentId);
        await harness.SeedOccupancyAsync(resident.PersonId);
        await harness.SeedPinCredentialAsync(resident.AccountId, "123456");
        await harness.SeedTenantMembershipAsync(
            tenantId, resident.AccountId, TenantMembershipRole.Viewer);
        var controller = harness.CreateController();

        var result = await controller.UnifiedLogin(new UnifiedLoginVm
        {
            Identifier = "+201000000001",
            Credential = "123456"
        });

        var redirect = Assert.IsType<Microsoft.AspNetCore.Mvc.RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("ResidentHome", redirect.ControllerName);
        harness.Authentication.Verify(
            a => a.SignInAsync(
                It.IsAny<HttpContext>(), It.IsAny<string>(),
                It.IsAny<System.Security.Claims.ClaimsPrincipal>(),
                It.IsAny<AuthenticationProperties?>()),
            Times.Once);
    }
}
