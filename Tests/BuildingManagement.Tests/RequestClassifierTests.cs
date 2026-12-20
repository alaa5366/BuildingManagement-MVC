using BuildingManagementMvc.Startup;
using Microsoft.AspNetCore.Http;

namespace BuildingManagement.Tests;

public class RequestClassifierTests
{
    [Theory]
    [InlineData("/api/payments", "", "", true)]
    [InlineData("/Expenses", "XMLHttpRequest", "", true)]
    [InlineData("/Expenses", "", "application/json", true)]
    [InlineData("/Expenses", "", "text/html,application/json", false)]
    [InlineData("/Expenses", "", "text/html", false)]
    [InlineData("/Expenses", "", "", false)]
    public void IsNonBrowserRequest_ClassifiesApiAndJsonClients(
        string path, string requestedWith, string accept, bool expected)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        if (requestedWith.Length > 0) context.Request.Headers["X-Requested-With"] = requestedWith;
        if (accept.Length > 0) context.Request.Headers.Accept = accept;

        Assert.Equal(expected, RequestClassifier.IsNonBrowserRequest(context.Request));
    }
}
