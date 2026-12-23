using BuildingManagement.SqlServerIntegration;
using System.Net;

namespace BuildingManagement.Tests;

/// <summary>
/// Integration tests that sign real users in through the web form and exercise the
/// invoice download, QR and WhatsApp draft actions end to end.
/// </summary>
[Collection(SqlServerIntegrationCollection.Name)]
public class InvoiceControllerIntegrationTests
{
    private const string ApartmentId = "e2e00000000000000000000000000003";

    [SqlServerFact]
    public async Task Resident_can_download_the_invoice_pdf_and_view_its_qr()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000099", E2EDatabaseSeeder.Pin, "resident:");

        var qr = await client.GetAsync("/Invoice/Qr");
        Assert.True(qr.StatusCode == HttpStatusCode.OK, "Qr returned " + (int)qr.StatusCode);
        Assert.Equal("image/png", qr.Content.Headers.ContentType?.MediaType);

        var pdf = await client.GetAsync("/Invoice/Download");
        Assert.True(pdf.StatusCode == HttpStatusCode.OK, "Download returned " + (int)pdf.StatusCode);
        Assert.Equal("application/pdf", pdf.Content.Headers.ContentType?.MediaType);
    }

    [SqlServerFact]
    public async Task Resident_cannot_open_the_whatsapp_draft()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000099", E2EDatabaseSeeder.Pin, "resident:");

        var response = await client.GetAsync($"/Invoice/WhatsApp?aptId={ApartmentId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SqlServerFact]
    public async Task Admin_can_view_the_qr_of_an_apartment_invoice()
    {
        await E2EDatabaseSeeder.SeedAsync(IntegrationAppFactory.ConnectionString!);
        await using var factory = new IntegrationAppFactory();
        var client = await WebSignIn.SignInAsync(factory, "01000000088", E2EDatabaseSeeder.Pin, "admin:");

        var response = await client.GetAsync($"/Invoice/Qr?aptId={ApartmentId}");

        Assert.True(response.StatusCode == HttpStatusCode.OK,
            "Qr returned " + (int)response.StatusCode);
        Assert.Equal("image/png", response.Content.Headers.ContentType?.MediaType);
    }
}
