using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using BuildingManagementMvc.Models;

namespace BuildingManagement.Tests;

/// <summary>
/// S02 coverage for the mobile finance category endpoints: listing, creation,
/// update, deletion and reordering against an in-memory building document.
/// </summary>
[Collection(MobileFinanceCoverageCollectionS02.Name)]
public sealed class MobileFinanceCategoriesCoverageS02Tests
{
    private static readonly string[] FinanceMappings = ["MapFinanceEndpoints23"];

    private static Task<MobileFinanceTestHostCoverageS02> CreateAdminHostAsync(
        Action<TestIdentityCoverageS02>? customizeClaims = null) =>
        MobileFinanceTestHostCoverageS02.CreateAsync(
            "admin", FinanceMappings, customizeClaims: customizeClaims);

    private static object CategoryBody(bool isExpense, string name, string? color = "#AABBCC") =>
        new { isExpense, name, color, active = true };

    [Fact]
    public async Task Listing_categories_returns_expense_and_revenue_items()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.GetAsync("/api/v1/mobile/finance/categories");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal(1, document.RootElement.GetProperty("expenses").GetArrayLength());
        Assert.Equal(1, document.RootElement.GetProperty("revenues").GetArrayLength());
    }

    [Fact]
    public async Task Listing_categories_is_forbidden_for_impersonated_admins()
    {
        await using var host = await CreateAdminHostAsync(identity =>
            identity.Claims.Add(new Claim("impersonated", "true")));

        var response = await host.Client.GetAsync("/api/v1/mobile/finance/categories");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Listing_categories_returns_not_found_when_the_building_is_missing()
    {
        await using var host = await CreateAdminHostAsync();
        host.BuildingStore.Current = null;

        var response = await host.Client.GetAsync("/api/v1/mobile/finance/categories");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Creating_a_category_persists_it_and_writes_audit()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/mobile/finance/categories", CategoryBody(true, "Water", "#112233"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal(1, host.BuildingStore.SaveCount);
        Assert.Contains(host.BuildingStore.Current!.ExpenseCategories,
            item => item.Name == "Water" && item.Color == "#112233");
        Assert.Contains(host.Audit.Calls, call => call.Action == "category.expense.add");
    }

    [Theory]
    [InlineData(" ", "#AABBCC")]
    [InlineData("#AABBCC", "#12345678901234567890X")]
    public async Task Creating_a_category_with_invalid_fields_is_rejected(string name, string color)
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PostAsJsonAsync(
            "/api/v1/mobile/finance/categories", CategoryBody(true, name, color));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Updating_a_category_persists_the_change()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PutAsJsonAsync(
            "/api/v1/mobile/finance/categories/exp-1",
            new { isExpense = true, name = "Updated utilities", color = "#00FF00", active = false });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var category = host.BuildingStore.Current!.ExpenseCategories.Single(item => item.Id == "exp-1");
        Assert.Equal("Updated utilities", category.Name);
        Assert.False(category.Active);
        Assert.Contains(host.Audit.Calls, call => call.Action == "category.expense.update");
    }

    [Fact]
    public async Task Updating_an_unknown_category_returns_not_found()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PutAsJsonAsync(
            "/api/v1/mobile/finance/categories/missing",
            new { isExpense = true, name = "Nope", color = "#00FF00", active = true });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Updating_a_category_with_an_oversized_id_is_rejected()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PutAsJsonAsync(
            "/api/v1/mobile/finance/categories/" + new string('x', 121),
            new { isExpense = true, name = "Nope", color = "#00FF00", active = true });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Deleting_a_category_removes_it()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.DeleteAsync(
            "/api/v1/mobile/finance/categories/exp-1?isExpense=true");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.DoesNotContain(host.BuildingStore.Current!.ExpenseCategories,
            item => item.Id == "exp-1");
        Assert.Contains(host.Audit.Calls, call => call.Action == "category.expense.delete");
    }

    [Fact]
    public async Task Deleting_a_category_that_is_in_use_deactivates_it()
    {
        await using var host = await CreateAdminHostAsync();
        var month = new MonthData();
        month.Expenses.Add(new Expense { Id = "x", CategoryId = "exp-1", Amount = 10m });
        host.BuildingStore.Current!.Months["2026-01"] = month;

        var response = await host.Client.DeleteAsync(
            "/api/v1/mobile/finance/categories/exp-1?isExpense=true");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(host.BuildingStore.Current.ExpenseCategories.Single(item => item.Id == "exp-1").Active);
        Assert.Contains(host.Audit.Calls, call => call.Action == "category.expense.deactivate");
    }

    [Fact]
    public async Task Deleting_an_unknown_category_returns_not_found()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.DeleteAsync(
            "/api/v1/mobile/finance/categories/missing?isExpense=false");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Reordering_categories_persists_the_new_order()
    {
        await using var host = await CreateAdminHostAsync();

        var response = await host.Client.PutAsJsonAsync(
            "/api/v1/mobile/finance/categories/order",
            new { isExpense = true, ids = new[] { "exp-1" } });

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(0, host.BuildingStore.Current!.ExpenseCategories.Single().Order);
        Assert.Contains(host.Audit.Calls, call => call.Action == "category.expense.reorder");
    }

    [Fact]
    public async Task Category_endpoints_are_forbidden_without_the_permission_grant()
    {
        await using var host = await MobileFinanceTestHostCoverageS02.CreateAsync("admin", FinanceMappings,
            seed: db => db.RolePermissions.RemoveRange(
                db.RolePermissions.Where(item => item.PermissionKey == "categories.manage")));

        var list = await host.Client.GetAsync("/api/v1/mobile/finance/categories");
        var create = await host.Client.PostAsJsonAsync(
            "/api/v1/mobile/finance/categories", CategoryBody(true, "Water"));
        var update = await host.Client.PutAsJsonAsync("/api/v1/mobile/finance/categories/exp-1",
            CategoryBody(true, "Water"));
        var delete = await host.Client.DeleteAsync("/api/v1/mobile/finance/categories/exp-1?isExpense=true");
        var order = await host.Client.PutAsJsonAsync("/api/v1/mobile/finance/categories/order",
            new { isExpense = true, ids = new[] { "exp-1" } });

        Assert.Equal(HttpStatusCode.Forbidden, list.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, create.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, update.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, delete.StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, order.StatusCode);
    }

    [Theory]
    [InlineData("[\"exp-1\",\"exp-1\"]")]
    [InlineData("[\"unknown\"]")]
    [InlineData("null")]
    public async Task Reordering_with_invalid_ids_is_rejected(string idsJson)
    {
        await using var host = await CreateAdminHostAsync();
        var ids = JsonDocument.Parse(idsJson).RootElement.ValueKind == JsonValueKind.Null
            ? null
            : JsonSerializer.Deserialize<List<string>>(idsJson);

        var response = await host.Client.PutAsJsonAsync(
            "/api/v1/mobile/finance/categories/order", new { isExpense = true, ids });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }
}
