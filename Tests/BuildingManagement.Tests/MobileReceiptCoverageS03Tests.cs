using BuildingManagementMvc.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace BuildingManagement.Tests;

/// <summary>
/// S03 coverage for the mobile deposit receipt endpoints (MobileApiRegistration.Wallet2.cs):
/// role/feature guards, size and content-type limits, form/file validation, image sniffing,
/// ownership checks, and the receipt download authorization paths.
/// </summary>
public sealed class MobileReceiptCoverageS03Tests
{
    private const string AttachRoute = "POST /api/v1/mobile/deposits/{id:guid}/receipt";
    private const string DownloadRoute = "GET /api/v1/mobile/deposits/{id:guid}/receipt";
    private const string ReceiptJson =
        """{"Success":true,"Path":"buildings/B1/receipts/r1","DeliveryType":"authenticated"}""";

    private static readonly byte[] PngBytes =
    [
        0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A,
        0x00, 0x00, 0x00, 0x0D, 0x49, 0x48, 0x44, 0x52,
        0x00, 0x00, 0x00, 0x01
    ];

    private static Task<HttpContext> AttachAsync(MobileWalletHostCoverageS03 host,
        Guid depositId, IFormFile? file, Action<HttpContext>? configure = null) =>
        host.InvokeAsync(AttachRoute, host.Database.Resident(), http =>
        {
            MobileWalletHostCoverageS03.RouteValues(http, ("id", depositId.ToString("D")));
            if (file is not null || configure is null)
                MobileWalletHostCoverageS03.FormBody(http, file);
            configure?.Invoke(http);
        });

    private static Task<HttpContext> DownloadAsync(MobileWalletHostCoverageS03 host,
        Guid depositId, System.Security.Claims.ClaimsPrincipal user) =>
        host.InvokeAsync(DownloadRoute, user, http =>
            MobileWalletHostCoverageS03.RouteValues(http, ("id", depositId.ToString("D"))));

    [Fact]
    public async Task Attaching_a_receipt_as_admin_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(AttachRoute, database.Admin(), http =>
        {
            MobileWalletHostCoverageS03.RouteValues(http, ("id", Guid.NewGuid().ToString("D")));
            MobileWalletHostCoverageS03.FormBody(http, MobileWalletHostCoverageS03.File(PngBytes));
        });

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_without_an_apartment_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await host.InvokeAsync(AttachRoute, database.Resident(apartmentId: null), http =>
        {
            MobileWalletHostCoverageS03.RouteValues(http, ("id", Guid.NewGuid().ToString("D")));
            MobileWalletHostCoverageS03.FormBody(http, MobileWalletHostCoverageS03.File(PngBytes));
        });

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_requires_the_wallet_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, Guid.NewGuid(), MobileWalletHostCoverageS03.File(PngBytes));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_over_the_request_size_limit_returns_413()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, Guid.NewGuid(), file: null,
            http => http.Request.ContentLength = 15 * 1024 * 1024 + 1);

        Assert.Equal(StatusCodes.Status413PayloadTooLarge, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_as_json_is_rejected()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, Guid.NewGuid(), file: null, http =>
            MobileWalletHostCoverageS03.JsonBody(http, """{"receipt":"not-a-file"}"""));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_without_a_file_is_rejected()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, Guid.NewGuid(), file: null);

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
        Assert.Contains("receipt", MobileWalletHostCoverageS03.ReadBody(context));
    }

    [Fact]
    public async Task Attaching_a_receipt_to_an_unknown_deposit_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, Guid.NewGuid(), MobileWalletHostCoverageS03.File(PngBytes));

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_an_invalid_image_is_rejected()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        var depositId = await database.AddDepositAsync();
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, depositId,
            MobileWalletHostCoverageS03.File("not an image"u8.ToArray()));

        Assert.Equal(StatusCodes.Status400BadRequest, context.Response.StatusCode);
    }

    [Fact]
    public async Task Attaching_a_receipt_when_storage_is_unavailable_returns_503()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        var depositId = await database.AddDepositAsync();
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await AttachAsync(host, depositId, MobileWalletHostCoverageS03.File(PngBytes));

        Assert.Equal(StatusCodes.Status503ServiceUnavailable, context.Response.StatusCode);
    }

    [Fact]
    public async Task Downloading_a_receipt_without_an_apartment_is_forbidden()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, Guid.NewGuid(), database.Resident(apartmentId: null));

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Downloading_a_receipt_requires_the_wallet_feature()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("invoices");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, Guid.NewGuid(), database.Resident());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }

    [Fact]
    public async Task Downloading_an_unknown_receipt_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, Guid.NewGuid(), database.Resident());

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Fact]
    public async Task Downloading_a_stored_receipt_without_storage_configuration_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        var depositId = await database.AddDepositAsync(PaymentDepositStatus.Confirmed, ReceiptJson);
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, depositId, database.Resident());

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Fact]
    public async Task Admin_downloading_an_unknown_receipt_returns_not_found()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, Guid.NewGuid(), database.Admin());

        Assert.Equal(StatusCodes.Status404NotFound, context.Response.StatusCode);
    }

    [Fact]
    public async Task Admin_downloading_a_receipt_requires_the_deposit_read_permission()
    {
        var database = new MobileWalletDatabaseCoverageS03();
        await database.SeedAsync("wallet");
        await using (var db = database.CreateDbContext())
        {
            db.RolePermissions.RemoveRange(await db.RolePermissions.ToListAsync());
            await db.SaveChangesAsync();
        }
        await using var host = await MobileWalletHostCoverageS03.CreateAsync(database);

        var context = await DownloadAsync(host, Guid.NewGuid(), database.Admin());

        Assert.Equal(StatusCodes.Status403Forbidden, context.Response.StatusCode);
    }
}
