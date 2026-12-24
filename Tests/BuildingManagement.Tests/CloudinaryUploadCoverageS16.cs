using System.Net.Sockets;
using BuildingManagementMvc.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace BuildingManagement.Tests;

/// <summary>
/// Coverage for <see cref="CloudinaryService"/> upload behavior: configuration guards,
/// stream validation, transport failures and the reported file-type normalization.
/// The success mapping after a real Cloudinary round trip cannot be intercepted
/// offline (the SDK's upload API does not expose its base address), so it is not tested here.
/// </summary>
public sealed class CloudinaryUploadCoverageS16
{
    private static readonly byte[] PngBytes =
        [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0, 0, 0];

    private static CloudinaryService CreateService(params (string Key, string Value)[] settings) =>
        new(new ConfigurationBuilder()
                .AddInMemoryCollection(settings.Select(s => new KeyValuePair<string, string?>(s.Key, s.Value)))
                .Build(),
            NullLogger<CloudinaryService>.Instance);

    private static CloudinaryService CreateConfiguredService() => CreateService(
        ("Cloudinary:CloudName", "demo"),
        ("Cloudinary:ApiKey", "key"),
        ("Cloudinary:ApiSecret", "secret"));

    private static int GetClosedLoopbackPort()
    {
        var listener = new TcpListener(System.Net.IPAddress.Loopback, 0);
        listener.Start();
        var port = ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    [Fact]
    public async Task Upload_returns_null_when_service_is_not_configured()
    {
        var service = CreateService();

        Assert.Null(await service.UploadReceiptAsync(new MemoryStream(PngBytes), "r.png", "b1", "a1"));
    }

    [Theory]
    [InlineData("Cloudinary:CloudName")]
    [InlineData("Cloudinary:ApiKey")]
    [InlineData("Cloudinary:ApiSecret")]
    public async Task Upload_returns_null_when_any_credential_is_missing(string missingKey)
    {
        var settings = new List<(string Key, string Value)>
        {
            ("Cloudinary:CloudName", "demo"),
            ("Cloudinary:ApiKey", "key"),
            ("Cloudinary:ApiSecret", "secret")
        };
        settings.RemoveAll(setting => setting.Key == missingKey);

        var service = CreateService(settings.ToArray());

        Assert.Null(await service.UploadReceiptAsync(new MemoryStream(PngBytes), "r.png", "b1", "a1"));
    }

    [Fact]
    public async Task Upload_rejects_streams_that_are_not_seekable()
    {
        var service = CreateConfiguredService();
        using var stream = new NonSeekableStream(PngBytes);

        Assert.Null(await service.UploadReceiptAsync(stream, "r.png", "b1", "a1"));
    }

    [Fact]
    public async Task Upload_rejects_empty_and_oversized_streams()
    {
        var service = CreateConfiguredService();

        Assert.Null(await service.UploadReceiptAsync(new MemoryStream(), "r.png", "b1", "a1"));
        Assert.Null(await service.UploadReceiptAsync(
            new MemoryStream(new byte[12 * 1024 * 1024 + 1]), "r.png", "b1", "a1"));
    }

    [Fact]
    public async Task Upload_rejects_content_that_is_not_an_allowed_image()
    {
        var service = CreateConfiguredService();

        Assert.Null(await service.UploadReceiptAsync(
            new MemoryStream("this is not an image"u8.ToArray()), "r.png", "b1", "a1"));
    }

    [Fact]
    public async Task Upload_returns_null_when_the_transport_fails()
    {
        var service = CreateConfiguredService();
        GetCloudinaryApi(service).ApiBaseAddress = $"http://127.0.0.1:{GetClosedLoopbackPort()}/";

        Assert.Null(await service.UploadReceiptAsync(new MemoryStream(PngBytes), "r.png", "b1", "a1"));
    }

    [Fact]
    public async Task Upload_returns_null_when_cancellation_is_requested()
    {
        var service = CreateConfiguredService();
        GetCloudinaryApi(service).ApiBaseAddress = $"http://127.0.0.1:{GetClosedLoopbackPort()}/";
        using var source = new CancellationTokenSource();
        source.Cancel();

        Assert.Null(await service.UploadReceiptAsync(
            new MemoryStream(PngBytes), "r.png", "b1", "a1", source.Token));
    }

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("png", "png")]
    [InlineData("PNG", "png")]
    [InlineData("  Png  ", "png")]
    [InlineData("JPEG", "jpg")]
    [InlineData("jpeg", "jpg")]
    [InlineData("image/webp", "webp")]
    [InlineData("image/jpeg", "jpg")]
    public void NormalizeFileType_MapsTheCloudinaryFormat(string? format, string expected)
    {
        var method = typeof(CloudinaryService).GetMethod(
            "NormalizeFileType", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!;

        Assert.Equal(expected, method.Invoke(null, new object?[] { format }));
    }

    private static CloudinaryDotNet.ApiShared GetCloudinaryApi(CloudinaryService service)
    {
        var cloudinary = (CloudinaryDotNet.Cloudinary)typeof(CloudinaryService)
            .GetField("_cloudinary", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .GetValue(service)!;
        return cloudinary.Api;
    }

    private sealed class NonSeekableStream(byte[] content) : MemoryStream(content)
    {
        public override bool CanSeek => false;
    }
}
