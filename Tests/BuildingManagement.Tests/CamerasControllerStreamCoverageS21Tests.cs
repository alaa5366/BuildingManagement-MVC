using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BuildingManagement.Tests;

/// <summary>
/// S21 coverage for the HLS stream proxy: base URL validation, playlist
/// rewriting edge cases, and segment content handling.
/// </summary>
public sealed class CamerasControllerStreamCoverageS21Tests : CamerasControllerCoverageS21TestBase
{
    [Theory]
    [InlineData("http://localhost:8888", false)]
    [InlineData("hls.test", true)]
    [InlineData("ftp://hls.test", true)]
    [InlineData("http://user:pass@hls.test", true)]
    [InlineData("http://hls.test/?token=1", true)]
    [InlineData("http://hls.test/#fragment", true)]
    public async Task Stream_WithAnInvalidHlsBaseUrl_Returns503(string hlsBaseUrl, bool development)
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });

        var result = await CreateController("admin", hlsBaseUrl: hlsBaseUrl, development: development)
            .Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status503ServiceUnavailable, status.StatusCode);
    }

    [Fact]
    public async Task Stream_WithoutConfigurationInDevelopment_UsesTheLocalhostFallback()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", hlsBaseUrl: null,
            responder: _ => SegmentResponse(new byte[] { 1, 2, 3 }, "video/mp2t"));

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        var file = Assert.IsType<FileContentResult>(result);
        Assert.Equal(new byte[] { 1, 2, 3 }, file.FileContents);
    }

    [Fact]
    public async Task Stream_AsSuperAdminWithoutABuildingClaim_ProxiesTheSegment()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("superadmin", buildingId: null,
            responder: _ => SegmentResponse(new byte[] { 9 }));

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        Assert.IsType<FileContentResult>(result);
    }

    [Theory]
    [InlineData("video/mp2t")]
    [InlineData("video/iso.segment")]
    [InlineData("video/mp4")]
    [InlineData("application/octet-stream")]
    [InlineData("audio/aac")]
    [InlineData("text/vtt")]
    public async Task Stream_ForAKnownSegmentMediaType_KeepsTheMediaType(string mediaType)
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin",
            responder: _ => SegmentResponse(new byte[] { 1, 2, 3 }, mediaType));

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        Assert.Equal(mediaType, Assert.IsType<FileContentResult>(result).ContentType);
    }

    [Fact]
    public async Task Stream_ForAnUnknownSegmentMediaType_FallsBackToOctetStream()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin",
            responder: _ => SegmentResponse(new byte[] { 1 }, "text/html"));

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        Assert.Equal("application/octet-stream", Assert.IsType<FileContentResult>(result).ContentType);
    }

    [Fact]
    public async Task Stream_WithAnOversizedSegmentContentLength_Returns502()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", responder: _ =>
        {
            var response = SegmentResponse(new byte[] { 1 });
            response.Content!.Headers.ContentLength = 20 * 1024 * 1024 + 1;
            return response;
        });

        var result = await controller.Stream(cameraId, "segment1.ts", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_RewritesPlaylistsWithBlankLinesAndRelativeKeyUris()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        const string playlist =
            "#EXTM3U\r\n\r\n#EXT-X-KEY:METHOD=AES-128,URI=\"keys/key.bin\"\r\n#EXTINF:2.0,\r\nsegment1.ts\r\n";
        var controller = CreateController("admin", responder: _ => PlaylistResponse(playlist));

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var content = Assert.IsType<ContentResult>(result);
        Assert.Contains("resource=keys/key.bin", content.Content);
        Assert.Contains("resource=segment1.ts", content.Content);
        Assert.Contains("\n\n", content.Content);
    }

    [Theory]
    [InlineData("segment1.ts?token=abc")]
    [InlineData("segment1.ts#fragment")]
    [InlineData("../other/segment1.ts")]
    public async Task Stream_WhenAPlaylistEntryIsNotAStreamResource_Returns502(string entry)
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", responder: _ => PlaylistResponse("#EXTM3U\n" + entry + "\n"));

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    [Fact]
    public async Task Stream_WhenTheProxyUrlCannotBeBuilt_Returns502()
    {
        var cameraId = await SeedDeviceAsync(channels: new[] { (1, "Lobby", true) });
        var controller = CreateController("admin", urlAction: _ => null,
            responder: _ => PlaylistResponse("#EXTM3U\nsegment1.ts\n"));

        var result = await controller.Stream(cameraId, "index.m3u8", default);

        var status = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status502BadGateway, status.StatusCode);
    }

    private static HttpResponseMessage SegmentResponse(byte[] bytes, string? mediaType = null)
    {
        var content = new ByteArrayContent(bytes);
        if (mediaType is not null) content.Headers.ContentType = new MediaTypeHeaderValue(mediaType);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
    }

    private static HttpResponseMessage PlaylistResponse(string playlist) =>
        new(HttpStatusCode.OK) { Content = new StringContent(playlist) };
}
