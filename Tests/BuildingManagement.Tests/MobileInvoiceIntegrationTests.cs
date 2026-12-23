using BuildingManagement.SqlServerIntegration;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests for the mobile invoice endpoints: a resident can issue and
/// download their invoice, while admins and malformed months are rejected.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class MobileInvoiceIntegrationTests
{
    private const string DeviceId = "integration-device-invoice";

    private static async Task<(HttpClient Client, string AccessToken)> SignInAsync(
        IntegrationAppFactory factory, string identifier)
    {
        var client = factory.CreateClient();
        var login = await client.PostAsJsonAsync("/api/v1/mobile/auth/login", new
        {
            identifier,
            credential = E2EDatabaseSeeder.Pin,
            deviceId = DeviceId
        });
        var body = await login.Content.ReadAsStringAsync();
        Assert.True(login.StatusCode == HttpStatusCode.OK,
            body + " Diagnostics: " + await IntegrationDiagnostics.DescribeAsync(factory));
        using var document = JsonDocument.Parse(body);
        var accessToken = document.RootElement.GetProperty("accessToken").GetString();
        Assert.False(string.IsNullOrWhiteSpace(accessToken));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        return (client, accessToken!);
    }

    [SqlServerFact]
    public async Task Resident_can_issue_and_download_the_current_invoice()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var issue = await client.PostAsJsonAsync("/api/v1/mobile/invoices/issue", new { month = (string?)null });
        var issueBody = await issue.Content.ReadAsStringAsync();
        Assert.True(issue.StatusCode == HttpStatusCode.OK, issueBody);
        using var document = JsonDocument.Parse(issueBody);
        var month = document.RootElement.GetProperty("month").GetString();
        Assert.False(string.IsNullOrWhiteSpace(document.RootElement.GetProperty("invoiceNumber").GetString()));
        Assert.False(string.IsNullOrWhiteSpace(month));

        var pdf = await client.GetAsync($"/api/v1/mobile/invoices/{month}/pdf");
        Assert.True(pdf.StatusCode == HttpStatusCode.OK, "PDF returned " + (int)pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
    }

    [SqlServerFact]
    public async Task Issue_invoice_with_an_invalid_month_is_rejected()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var issue = await client.PostAsJsonAsync("/api/v1/mobile/invoices/issue", new { month = "2026-13" });

        Assert.Equal(HttpStatusCode.BadRequest, issue.StatusCode);
    }

    [SqlServerFact]
    public async Task Invoice_pdf_with_an_invalid_month_returns_bad_request()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000099");

        var pdf = await client.GetAsync("/api/v1/mobile/invoices/not-a-month/pdf");

        Assert.Equal(HttpStatusCode.BadRequest, pdf.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_cannot_download_a_resident_invoice_pdf()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var pdf = await client.GetAsync($"/api/v1/mobile/invoices/{DateTime.UtcNow:yyyy-MM}/pdf");

        Assert.Equal(HttpStatusCode.Forbidden, pdf.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_cannot_issue_a_resident_invoice()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var (client, _) = await SignInAsync(factory, "01000000088");

        var issue = await client.PostAsJsonAsync("/api/v1/mobile/invoices/issue", new { month = (string?)null });

        Assert.Equal(HttpStatusCode.Forbidden, issue.StatusCode);
    }
}
