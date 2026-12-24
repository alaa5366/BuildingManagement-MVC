using BuildingManagementMvc.Models;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for the <see cref="CloudinaryService.DownloadReceiptAsync"/> guards:
/// service configuration, asset path validation and delivery-type allow-listing.
/// Requests that pass the guards are cancelled before any network round trip, which
/// also verifies the cancellation rethrow contract.
/// </summary>
public sealed class CloudinaryDownloadCoverageS16
{
    private static CloudinaryService CreateService(bool configured)
    {
        var settings = configured
            ? new[]
            {
                new KeyValuePair<string, string?>("Cloudinary:CloudName", "demo"),
                new KeyValuePair<string, string?>("Cloudinary:ApiKey", "key"),
                new KeyValuePair<string, string?>("Cloudinary:ApiSecret", "secret")
            }
            : Array.Empty<KeyValuePair<string, string?>>();
        return new CloudinaryService(
            new ConfigurationBuilder().AddInMemoryCollection(settings).Build(),
            NullLogger<CloudinaryService>.Instance);
    }

    private static ReceiptData Receipt(string path, string deliveryType = "authenticated") =>
        new() { Path = path, DeliveryType = deliveryType };

    private static CancellationToken CancelledToken()
    {
        var source = new CancellationTokenSource();
        source.Cancel();
        return source.Token;
    }

    [Fact]
    public async Task Download_returns_null_when_service_is_not_configured()
    {
        var service = CreateService(configured: false);

        Assert.Null(await service.DownloadReceiptAsync(Receipt("buildings/b1/receipts/asset")));
    }

    [Fact]
    public async Task Download_rejects_missing_or_unsafe_asset_paths()
    {
        var service = CreateService(configured: true);
        var unsafePaths = new[]
        {
            "",
            "   ",
            new string('a', 513),
            "buildings/../secret",
            @"buildings\receipt",
            "buildings/receipt?token=1",
            "buildings/receipt#fragment"
        };

        foreach (var path in unsafePaths)
            Assert.Null(await service.DownloadReceiptAsync(Receipt(path)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("private")]
    [InlineData("fetch")]
    [InlineData("authenticated ")]
    public async Task Download_rejects_delivery_types_outside_the_allow_list(string? deliveryType)
    {
        var service = CreateService(configured: true);

        Assert.Null(await service.DownloadReceiptAsync(
            new ReceiptData { Path = "buildings/b1/receipts/asset", DeliveryType = deliveryType! }));
    }

    [Theory]
    [InlineData("authenticated")]
    [InlineData("AUTHENTICATED")]
    [InlineData("upload")]
    public async Task Download_builds_a_cloudinary_url_for_allowed_delivery_types(string deliveryType)
    {
        var service = CreateService(configured: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.DownloadReceiptAsync(Receipt("buildings/b1/receipts/asset", deliveryType), CancelledToken()));
    }

    [Fact]
    public async Task Download_accepts_a_path_at_the_maximum_length_before_cancelling()
    {
        var service = CreateService(configured: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            service.DownloadReceiptAsync(Receipt(new string('a', 512)), CancelledToken()));
    }
}
