using BuildingManagementMvc.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using System.Security.Claims;

namespace BuildingManagement.Tests;

public class BuildingWriteLockFilterTests
{
    private static ActionExecutingContext CreateContext(
        string method, string? buildingIdClaim = null, Dictionary<string, object?>? arguments = null)
    {
        var claims = buildingIdClaim == null
            ? Array.Empty<Claim>()
            : new[] { new Claim("buildingId", buildingIdClaim) };
        var http = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"))
        };
        http.Request.Method = method;

        return new ActionExecutingContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor()),
            new List<IFilterMetadata>(),
            arguments ?? new Dictionary<string, object?>(),
            controller: null!);
    }

    private static ActionExecutionDelegate Next(ActionExecutingContext context, Action? onRun = null) =>
        () =>
        {
            onRun?.Invoke();
            return Task.FromResult(new ActionExecutedContext(
                context, new List<IFilterMetadata>(), controller: null!));
        };

    [Theory]
    [InlineData("GET")]
    [InlineData("HEAD")]
    public async Task ReadRequests_DoNotTakeTheWriteLock(string method)
    {
        var filter = new BuildingWriteLockFilter();
        var context = CreateContext(method, "b1");
        var called = false;

        await filter.OnActionExecutionAsync(context, Next(context, () => called = true));

        Assert.True(called);
    }

    [Theory]
    [InlineData("POST")]
    [InlineData("PUT")]
    [InlineData("PATCH")]
    [InlineData("DELETE")]
    public async Task WriteRequests_ContinueUnderTheLock(string method)
    {
        var filter = new BuildingWriteLockFilter();
        var context = CreateContext(method, "lock-claim-" + Guid.NewGuid().ToString("N"));
        var called = false;

        await filter.OnActionExecutionAsync(context, Next(context, () => called = true));

        Assert.True(called);
    }

    [Fact]
    public async Task WriteRequests_UseTheBuildingIdArgument_WhenThereIsNoClaim()
    {
        var filter = new BuildingWriteLockFilter();
        var buildingId = "lock-arg-" + Guid.NewGuid().ToString("N");
        var context = CreateContext("POST",
            arguments: new Dictionary<string, object?> { ["buildingId"] = buildingId });
        var called = false;

        await filter.OnActionExecutionAsync(context, Next(context, () => called = true));

        Assert.True(called);
    }

    [Fact]
    public async Task WriteRequests_WithoutAnyBuilding_StillContinue()
    {
        var filter = new BuildingWriteLockFilter();
        var context = CreateContext("POST");
        var called = false;

        await filter.OnActionExecutionAsync(context, Next(context, () => called = true));

        Assert.True(called);
    }

    [Fact]
    public async Task ConcurrentWritesToTheSameBuilding_AreSerialized()
    {
        var buildingId = "lock-serialize-" + Guid.NewGuid().ToString("N");
        var active = 0;
        var maximumActive = 0;

        async Task RunAsync()
        {
            var filter = new BuildingWriteLockFilter();
            var context = CreateContext("POST", buildingId);
            await filter.OnActionExecutionAsync(context, async () =>
            {
                var current = Interlocked.Increment(ref active);
                InterlockedMax(ref maximumActive, current);
                await Task.Delay(50);
                Interlocked.Decrement(ref active);
                return new ActionExecutedContext(context, new List<IFilterMetadata>(), controller: null!);
            });
        }

        await Task.WhenAll(RunAsync(), RunAsync());

        Assert.Equal(1, maximumActive);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        int current;
        while ((current = Volatile.Read(ref target)) < value)
        {
            if (Interlocked.CompareExchange(ref target, value, current) == current) return;
        }
    }
}
