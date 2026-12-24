using BuildingManagementMvc.Data.Entities;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="BuildingManagementMvc.Controllers.WalletController.Index"/>:
/// resolving the active period, filtering soft-deleted floors/apartments, and mapping
/// pending and historical deposits back to their apartments.
/// </summary>
public sealed class WalletControllerIndexCoverageS11Tests : WalletControllersCoverageS11
{
    [Fact]
    public async Task Index_WithoutAMonth_UsesTheActivePeriodKey()
    {
        await SeedBuildingAsync();
        await SeedPeriodAsync(CurrentMonth, coversNow: true);
        var controller = CreateWalletController();

        var result = await controller.Index(null);

        Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(result);
        Assert.Equal(CurrentMonth, controller.ViewBag.Month);
    }

    [Fact]
    public async Task Index_WithDepositsAndDeletedRows_MapsTheActiveWalletView()
    {
        await SeedBuildingAsync(deletedFloor: true, deletedApartment: true);
        var periodId = await SeedPeriodAsync("2026-12");
        await SeedDepositAsync(periodId, ApartmentId, PaymentDepositStatus.Pending);
        await SeedDepositAsync(periodId, "ghost-apt", PaymentDepositStatus.Pending);
        await SeedDepositAsync(periodId, ApartmentId, PaymentDepositStatus.Confirmed);
        var controller = CreateWalletController();

        var result = await controller.Index("2026-12");

        Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(result);
        var pending = Assert.IsType<PagedResult<(Apartment Apt, Deposit Deposit, string MonthKey)>>(
            (object)controller.ViewBag.Pending);
        Assert.Equal(2, pending.TotalItems);
        Assert.Contains(pending.Items, item => item.Apt.Id == "ghost-apt" && item.Apt.Number == 0);
        var history = Assert.IsType<List<(Apartment Apt, Deposit Deposit, string MonthKey)>>(
            (object)controller.ViewBag.DepositHistory);
        Assert.Single(history);
        var balances = Assert.IsType<PagedResult<(Apartment Apt, decimal Balance)>>(
            (object)controller.ViewBag.Balances);
        Assert.Single(balances.Items);
    }

    [Fact]
    public async Task Index_WithAPageSize_ExposesItInTheRouteValues()
    {
        await SeedBuildingAsync();
        await SeedPeriodAsync("2026-12");
        var controller = CreateWalletController();

        var result = await controller.Index("2026-12", page: 1, pageSize: 10);

        Assert.IsType<Microsoft.AspNetCore.Mvc.ViewResult>(result);
        var routeValues = Assert.IsType<Dictionary<string, string?>>((object)controller.ViewBag.RouteValues);
        Assert.Equal("10", routeValues["pageSize"]);
        Assert.Equal("2026-12", routeValues["month"]);
    }
}
