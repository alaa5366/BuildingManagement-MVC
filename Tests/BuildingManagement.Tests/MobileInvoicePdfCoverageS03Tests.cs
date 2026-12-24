using Microsoft.AspNetCore.Http;
using Moq;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for the mobile invoice PDF download (MobileApiRegistration.Wallet2.cs):
/// resident-only guards, month validation, the HTTPS public web-base policy, PDF rendering
/// with culture negotiation, cache headers, and the audit entry.
/// </summary>
public sealed class MobileInvoicePdfCoverageS03Tests
{
    private const string PdfRoute = "GET /api/v1/mobile/invoices/{month}/pdf";

    private static readonly Lazy<bool> PdfReady = new(() =>
    {
        QuestPDF.Settings.License = LicenseType.Community;
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null &&
               !File.Exists(Path.Combine(directory.FullName, "BuildingManagementMvc.slnx")))
            directory = directory.Parent;
        foreach (var file in Directory.GetFiles(Path.Combine(directory!.FullName, "wwwroot", "fonts"), "*.ttf"))
        {
            using var stream = File.OpenRead(file);
            FontManager.RegisterFont(stream);
        }
        return true;
    });

    private static string CurrentMonth => DateTime.UtcNow.ToString("yyyy-MM");

    private static Task<HttpContext> GetPdfAsync(MobileWalletHostCoverageS03 host, string month,
        Action<HttpContext>? configure = null)
    {
        _ = PdfReady.Value;
        return host.InvokeAsync(PdfRoute, host.Database.Resident(), http =>
        {
            MobileWalletHostCoverageS03.RouteValues(http, ("month", month));
            configure?.Invoke(http);
        });
    }

    [Fact]
    public async Task Pdf_download_as_admin_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(PdfRoute, database.Admin(), http =>
            MobileWalletHostCoverageS03.RouteValues(http, ("month", CurrentMonth)));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Pdf_download_with_an_invalid_month_is_bad_request()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await GetPdfAsync(host, "2026-13");

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task Pdf_download_outside_development_requires_an_https_web_base_url()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(
            database, development: false, webBaseUrl: "http://example.test");

        var context = await GetPdfAsync(host, CurrentMonth);

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
        host.Audit.Verify(a => a.LogAsync(It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<string?>(),
            It.IsAny<string?>(), It.IsAny<string?>(), It.IsAny<object?>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Pdf_download_in_development_accepts_an_http_web_base_url_and_audits()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(
            database, development: true, webBaseUrl: "http://localhost:5000");

        var context = await GetPdfAsync(host, CurrentMonth);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
        Assert.Equal("application/pdf", context.Response.ContentType);
        Assert.Equal("private, no-store, no-cache, max-age=0", context.Response.Headers.CacheControl.ToString());
        Assert.True(context.Response.Body.Length > 1000);
        host.Audit.Verify(a => a.LogAsync("mobile_invoice_pdf_download",
            MobileWalletDatabaseCoverageS03.BuildingId, MobileWalletDatabaseCoverageS03.ApartmentId,
            database.ResidentAccountId.ToString("D"), "resident", It.IsAny<object?>(), It.IsAny<string>()),
            Times.Once);
    }

    [Theory]
    [InlineData("ar-EG")]
    [InlineData("!!")]
    public async Task Pdf_download_negotiates_the_accept_language(string culture)
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await GetPdfAsync(host, CurrentMonth,
            http => http.Request.Headers.AcceptLanguage = culture);

        Assert.Equal(StatusCodes.Status200OK, context.Response.StatusCode);
    }

    [Fact]
    public async Task Pdf_download_requires_the_invoices_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await GetPdfAsync(host, CurrentMonth);

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Pdf_download_for_a_missing_period_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet", "invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await GetPdfAsync(host, "2020-01");

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }
}
